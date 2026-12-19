#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Yandex Music Mod cross-platform patcher (Linux / macOS).

Windows uses the C# installer from the repository root.

This script is meant to be run by the platform install.sh wrappers:
  sudo ./install.sh
  sudo ./uninstall.sh
  ./status.sh
"""
import argparse
import hashlib
import json
import os
import plistlib
import shutil
import struct
import subprocess
import sys
from pathlib import Path

MOD_VERSION = "1.3.0"
MARKER_START = "/* YM-MOD START v1.3.0 */"
MARKER_END = "/* YM-MOD END */"
ANY_MARKER = "/* YM-MOD START"
PACKAGE_DIR = Path(__file__).resolve().parent
MOD_DIR_NAME = "YandexMusicMod"

WEBPREFS_OLD = '''    autoplayPolicy: "no-user-gesture-required",
    preload: path.join(__dirname, "preload.js")'''
WEBPREFS_NEW = '''    autoplayPolicy: "no-user-gesture-required",
    backgroundThrottling: true,
    preload: path.join(__dirname, "preload.js")'''

MENU_OLD = '''  return electron.Menu.buildFromTemplate(template);
};
const updateTrayMenu = (window) => {'''
MENU_NEW = '''  if (typeof globalThis.__ymModAddMenuItems === "function") {
    try {
      globalThis.__ymModAddMenuItems(template, window);
    } catch (error) {
      console.error("YM-MOD menu error", error);
    }
  }
  return electron.Menu.buildFromTemplate(template);
};
const updateTrayMenu = (window) => {'''

SCHEMES_OLD = '''  electron.protocol.registerSchemesAsPrivileged([
    {
      scheme: serveOptions.protocol,
      privileges: {
        standard: true,
        secure: true,
        allowServiceWorkers: true,
        supportFetchAPI: true,
        corsEnabled: true
      }
    }
  ]);'''
SCHEMES_NEW = '''  electron.protocol.registerSchemesAsPrivileged([
    {
      scheme: serveOptions.protocol,
      privileges: {
        standard: true,
        secure: true,
        allowServiceWorkers: true,
        supportFetchAPI: true,
        corsEnabled: true
      }
    },
    {
      scheme: "ymmod",
      privileges: {
        standard: true,
        secure: true,
        supportFetchAPI: true,
        stream: true,
        corsEnabled: true
      }
    }
  ]);'''


class PatchError(Exception):
    pass


def say(text=""):
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except Exception:
        pass
    print(text, flush=True)


def sha256_hex(data):
    return hashlib.sha256(data).hexdigest()


# ------------------------------------------------------------------
# ASAR
# ------------------------------------------------------------------

def parse_asar_bytes(data):
    if len(data) < 16:
        raise PatchError("app.asar повреждён (слишком маленький файл)")
    size_pickle, header_pickle_size = struct.unpack_from("<II", data, 0)
    payload_size, json_len = struct.unpack_from("<II", data, 8)
    if size_pickle != 4:
        raise PatchError("app.asar имеет неожиданный формат (size pickle)")
    if header_pickle_size < 8 or header_pickle_size > len(data) - 8:
        raise PatchError("app.asar имеет неожиданный размер заголовка")
    if json_len > header_pickle_size - 8:
        raise PatchError("app.asar имеет неожиданную длину JSON-заголовка")
    header_json = data[16:16 + json_len]
    header = json.loads(header_json.decode("utf-8"))
    data_start = 8 + header_pickle_size
    return header, data_start, header_json


def read_asar(path):
    data = path.read_bytes()
    header, data_start, header_json = parse_asar_bytes(data)
    return data, header, data_start, header_json


def get_leaf(header, file_path):
    node = header
    parts = file_path.split("/")
    for part in parts[:-1]:
        node = node["files"][part]
    return node["files"][parts[-1]]


def read_leaf_bytes(data, data_start, meta):
    if meta.get("unpacked") or "link" in meta:
        raise PatchError("Файл распакован вне app.asar — этот формат не поддерживается")
    offset = int(meta["offset"])
    size = int(meta["size"])
    return data[data_start + offset:data_start + offset + size]


def iter_leaves(node, prefix=""):
    for name, meta in node.get("files", {}).items():
        path = f"{prefix}/{name}" if prefix else name
        if "files" in meta:
            yield from iter_leaves(meta, path)
        else:
            yield path, meta


def compute_integrity(blob, template=None):
    template = template or {}
    block_size = int(template.get("blockSize", 4194304))
    blocks = [sha256_hex(blob[i:i + block_size]) for i in range(0, len(blob), block_size)]
    return {
        "algorithm": "SHA256",
        "hash": sha256_hex(blob),
        "blockSize": block_size,
        "blocks": blocks,
    }


def build_asar(original_data, original_header, data_start, replacements):
    header = json.loads(json.dumps(original_header))
    leaves = list(iter_leaves(header))
    blobs = {}
    for path, meta in leaves:
        if meta.get("unpacked") or "link" in meta:
            continue
        blobs[path] = replacements[path] if path in replacements else read_leaf_bytes(original_data, data_start, meta)

    offset = 0
    chunks = []
    for path, meta in leaves:
        if path not in blobs:
            continue
        blob = blobs[path]
        meta["size"] = len(blob)
        meta["offset"] = str(offset)
        if "integrity" in meta:
            meta["integrity"] = compute_integrity(blob, meta["integrity"])
        offset += len(blob)
        chunks.append(blob)

    header_json = json.dumps(header, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    pad = (4 - (len(header_json) % 4)) % 4
    payload_size = 4 + len(header_json) + pad
    header_pickle_size = payload_size + 4
    prefix = struct.pack("<II", 4, header_pickle_size)
    header_pickle = struct.pack("<II", payload_size, len(header_json)) + header_json + (b"\x00" * pad)
    return b"".join([prefix, header_pickle, *chunks]), header_json


def verify_asar_integrity(data):
    header, data_start, header_json = parse_asar_bytes(data)
    for path, meta in iter_leaves(header):
        if meta.get("unpacked") or "link" in meta or not meta.get("integrity"):
            continue
        blob = read_leaf_bytes(data, data_start, meta)
        integrity = meta["integrity"]
        if sha256_hex(blob) != integrity.get("hash"):
            raise PatchError("Самопроверка: не совпал хеш файла " + path)
        block_size = int(integrity.get("blockSize", 4194304))
        blocks = integrity.get("blocks") or []
        actual = [sha256_hex(blob[i:i + block_size]) for i in range(0, len(blob), block_size)]
        if blocks != actual:
            raise PatchError("Самопроверка: не совпали блоки файла " + path)
    return sha256_hex(header_json)


def patch_index_text(index_text, runtime_text):
    if MARKER_START in index_text and MARKER_END in index_text:
        raise PatchError("ALREADY_PATCHED")
    text = index_text
    for old, new, label in [
        (WEBPREFS_OLD, WEBPREFS_NEW, "webPreferences"),
        (MENU_OLD, MENU_NEW, "tray menu"),
        (SCHEMES_OLD, SCHEMES_NEW, "custom scheme"),
    ]:
        if text.count(old) != 1:
            raise PatchError(
                "Не найден подходящий фрагмент кода (" + label + "). "
                "Похоже, версия приложения изменилась и пока не поддерживается."
            )
        text = text.replace(old, new, 1)
    return text.rstrip("\n") + "\n\n" + runtime_text.replace("\r\n", "\n").rstrip("\n") + "\n"


# ------------------------------------------------------------------
# Platform discovery
# ------------------------------------------------------------------

def find_app(platform, explicit=None):
    candidates = []
    if explicit:
        p = Path(explicit).expanduser()
        if p.is_dir():
            if p.name.endswith(".app"):
                candidates.append(p / "Contents" / "Resources" / "app.asar")
            else:
                candidates.append(p / "resources" / "app.asar")
                candidates.append(p / "Contents" / "Resources" / "app.asar")
        else:
            candidates.append(p)
    if platform == "linux":
        candidates += [
            Path("/opt/Яндекс Музыка/resources/app.asar"),
            Path("/opt/yandex-music/resources/app.asar"),
            Path("/usr/lib/yandex-music/resources/app.asar"),
            Path("/usr/share/yandex-music/resources/app.asar"),
        ]
        try:
            candidates += list(Path("/opt").glob("*/resources/app.asar"))
        except Exception:
            pass
    elif platform == "macos":
        home = Path.home()
        candidates += [
            Path("/Applications/Яндекс Музыка.app/Contents/Resources/app.asar"),
            Path("/Applications/Yandex Music.app/Contents/Resources/app.asar"),
            home / "Applications/Яндекс Музыка.app/Contents/Resources/app.asar",
            home / "Applications/Yandex Music.app/Contents/Resources/app.asar",
        ]
    seen = set()
    for asar in candidates:
        try:
            key = str(asar.resolve()).lower()
        except Exception:
            key = str(asar).lower()
        if key in seen:
            continue
        seen.add(key)
        if not asar.is_file():
            continue
        try:
            data, header, data_start, _ = read_asar(asar)
            pkg = json.loads(read_leaf_bytes(data, data_start, get_leaf(header, "package.json")).decode("utf-8"))
            if pkg.get("name") != "YandexMusic":
                continue
        except Exception:
            continue
        if platform == "linux":
            app_root = asar.parent.parent
            exe = app_root / "yandexmusic"
            return asar, app_root, exe
        app_root = asar.parent.parent.parent
        plist = app_root / "Contents" / "Info.plist"
        return asar, app_root, plist
    raise PatchError("Не найдена установленная Яндекс Музыка. Укажите путь: --app /путь/к/приложению")


def ensure_closed(platform, app_root, exe=None):
    if platform == "linux":
        try:
            prefix = str(app_root.resolve()) + os.sep
        except Exception:
            prefix = str(app_root) + os.sep
        for proc in Path("/proc").glob("[0-9]*"):
            try:
                target = os.readlink(proc / "exe")
            except Exception:
                continue
            if target.startswith(prefix) or "yandexmusic" in Path(target).name.lower():
                raise PatchError("Яндекс Музыка запущена. Полностью закройте приложение и повторите.")
        return
    # macOS
    try:
        names = {Path(app_root).name, "Яндекс Музыка", "Yandex Music"}
        for name in names:
            result = subprocess.run(["pgrep", "-x", name], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            if result.returncode == 0:
                raise PatchError("Яндекс Музыка запущена. Полностью закройте приложение и повторите.")
    except FileNotFoundError:
        pass


def default_mod_dir(platform):
    home = Path.home()
    if platform == "linux":
        xdg = os.environ.get("XDG_CONFIG_HOME")
        base = Path(xdg) if xdg else home / ".config"
    else:
        base = home / "Library" / "Application Support"
    return base / MOD_DIR_NAME


def chown_tree(path, owner):
    if not owner:
        return
    user = owner.split(":", 1)[0]
    group = owner.split(":", 1)[1] if ":" in owner else None
    try:
        import pwd
        uid = pwd.getpwnam(user).pw_uid
    except Exception:
        return
    gid = -1
    if group:
        try:
            import grp
            gid = grp.getgrnam(group).gr_gid
        except Exception:
            gid = -1
    for root, dirs, files in os.walk(path):
        for item in [root] + [os.path.join(root, n) for n in files]:
            try:
                os.chown(item, uid, gid)
            except Exception:
                pass


def copy_companions(mod_dir, owner):
    mod_dir.mkdir(parents=True, exist_ok=True)
    backgrounds = mod_dir / "backgrounds"
    backgrounds.mkdir(parents=True, exist_ok=True)
    files = ["runtime.js", "ui.js", "ui.css", "README.txt"]
    for name in files:
        src = PACKAGE_DIR / name
        dst = mod_dir / name
        if src.is_file():
            shutil.copy2(src, dst)
    cfg_src = PACKAGE_DIR / "config.json"
    cfg_dst = mod_dir / "config.json"
    if cfg_src.is_file() and not cfg_dst.exists():
        shutil.copy2(cfg_src, cfg_dst)
    bg_src = PACKAGE_DIR / "backgrounds" / "default.jpg"
    bg_dst = backgrounds / "default.jpg"
    if bg_src.is_file() and not bg_dst.exists():
        shutil.copy2(bg_src, bg_dst)
    chown_tree(mod_dir, owner)


# ------------------------------------------------------------------
# macOS plist
# ------------------------------------------------------------------

def load_plist(path):
    data = path.read_bytes()
    fmt = plistlib.FMT_BINARY if data.startswith(b"bplist") else plistlib.FMT_XML
    return plistlib.loads(data), fmt


def save_plist(path, plist, fmt):
    data = plistlib.dumps(plist, fmt=fmt, sort_keys=False)
    path.write_bytes(data)


def get_mac_integrity_hash(plist):
    entry = plist.get("ElectronAsarIntegrity") or {}
    for key in ("Resources/app.asar", "resources/app.asar"):
        item = entry.get(key)
        if isinstance(item, dict) and item.get("hash"):
            return key, item["hash"]
    return None, None


# ------------------------------------------------------------------
# Commands
# ------------------------------------------------------------------

def cmd_status(platform, mod_dir, app_override=None):
    asar, app_root, extra = find_app(platform, app_override)
    data, header, data_start, header_json = read_asar(asar)
    pkg = json.loads(read_leaf_bytes(data, data_start, get_leaf(header, "package.json")).decode("utf-8"))
    index_text = read_leaf_bytes(data, data_start, get_leaf(header, "index.js")).decode("utf-8", errors="replace")
    patched = ANY_MARKER in index_text
    header_hash = sha256_hex(header_json)
    say("Приложение: " + str(asar))
    say("Версия: " + str(pkg.get("version", "?")))
    say("Мод: " + ("установлен (v" + MOD_VERSION + ")" if patched else "не установлен"))
    if platform == "macos":
        plist_path = extra
        try:
            plist, _ = load_plist(plist_path)
            key, plist_hash = get_mac_integrity_hash(plist)
            say("Целостность asar/Info.plist: " + ("OK" if plist_hash == header_hash else "НЕ СОВПАДАЕТ"))
        except Exception as error:
            say("Info.plist: ошибка чтения: " + str(error))
    backup_dir = mod_dir / "backup"
    backups = sorted(backup_dir.glob("app.asar.*.orig")) if backup_dir.is_dir() else []
    say("Бэкапы: " + (", ".join(p.name for p in backups) if backups else "нет"))
    say("Папка мода: " + str(mod_dir))


def cmd_install(platform, mod_dir, owner=None, app_override=None, sign=True):
    asar, app_root, extra = find_app(platform, app_override)
    ensure_closed(platform, app_root, None)
    runtime_path = PACKAGE_DIR / "runtime.js"
    if not runtime_path.is_file():
        raise PatchError("Рядом с patcher.py нет runtime.js")
    runtime_text = runtime_path.read_text(encoding="utf-8")

    current_data, current_header, current_start, current_json = read_asar(asar)
    pkg = json.loads(read_leaf_bytes(current_data, current_start, get_leaf(current_header, "package.json")).decode("utf-8"))
    version = str(pkg.get("version", "unknown"))
    current_index = read_leaf_bytes(current_data, current_start, get_leaf(current_header, "index.js")).decode("utf-8")
    current_header_hash = sha256_hex(current_json)

    backup_dir = mod_dir / "backup"
    backup_dir.mkdir(parents=True, exist_ok=True)
    backup_asar = backup_dir / ("app.asar." + version + ".orig")

    if ANY_MARKER in current_index:
        if not backup_asar.is_file():
            raise PatchError(
                "В приложении уже установлена другая версия мода, а оригинальный app.asar не найден.\n"
                "Запустите uninstall.sh; если не поможет — переустановите Яндекс Музыку официально."
            )
        base_data = backup_asar.read_bytes()
        base_header, base_start, base_json = parse_asar_bytes(base_data)
        base_pkg = json.loads(read_leaf_bytes(base_data, base_start, get_leaf(base_header, "package.json")).decode("utf-8"))
        if str(base_pkg.get("version")) != version:
            raise PatchError("Бэкап app.asar от другой версии приложения. Переустановите Яндекс Музыку.")
        if platform == "macos":
            plist_path = extra
            plist, fmt = load_plist(plist_path)
            key, plist_hash = get_mac_integrity_hash(plist)
            if not key:
                raise PatchError("В Info.plist нет ElectronAsarIntegrity — эта версия приложения не поддерживается.")
            if plist_hash not in (current_header_hash, sha256_hex(base_json)):
                raise PatchError("Хеш app.asar в Info.plist не совпадает с текущим приложением. Переустановите Яндекс Музыку.")
    else:
        base_data = current_data
        base_header, base_start, base_json = current_header, current_start, current_json
        if platform == "macos":
            plist_path = extra
            plist, fmt = load_plist(plist_path)
            key, plist_hash = get_mac_integrity_hash(plist)
            if not key:
                raise PatchError("В Info.plist нет ElectronAsarIntegrity — эта версия приложения не поддерживается.")
            if plist_hash != current_header_hash:
                raise PatchError("Хеш app.asar в Info.plist не совпадает с приложением. Переустановите Яндекс Музыку.")
        if not backup_asar.is_file():
            shutil.copy2(asar, backup_asar)
            say("Создан бэкап оригинала: " + str(backup_asar))

    if not backup_asar.is_file():
        shutil.copy2(asar, backup_asar)
        say("Создан бэкап оригинала: " + str(backup_asar))
        base_data = current_data
        base_header, base_start, base_json = current_header, current_start, current_json

    base_index = read_leaf_bytes(base_data, base_start, get_leaf(base_header, "index.js")).decode("utf-8")
    try:
        patched_index = patch_index_text(base_index, runtime_text)
    except PatchError as error:
        if str(error) == "ALREADY_PATCHED":
            say("Мод уже установлен в Яндекс Музыке " + version + ".")
            copy_companions(mod_dir, owner)
            return 0
        raise
    new_asar, new_header_json = build_asar(base_data, base_header, base_start, {"index.js": patched_index.encode("utf-8")})
    new_header_hash = sha256_hex(new_header_json)
    verify_asar_integrity(new_asar)

    tmp = asar.with_name(asar.name + ".ymmod.tmp")
    shutil.copy2(asar, tmp)
    with open(tmp, "wb") as handle:
        handle.write(new_asar)
        handle.flush()
        os.fsync(handle.fileno())
    os.replace(tmp, asar)

    if platform == "macos":
        plist, fmt = load_plist(extra)
        integrity = plist.get("ElectronAsarIntegrity") or {}
        key = "Resources/app.asar" if "Resources/app.asar" in integrity else "resources/app.asar"
        integrity[key] = {"algorithm": "SHA256", "hash": new_header_hash}
        plist["ElectronAsarIntegrity"] = integrity
        save_plist(extra, plist, fmt)
        # re-sign is done by install.sh, because the app is in /Applications.

    copy_companions(mod_dir, owner)
    say("Готово: мод установлен в Яндекс Музыку " + version + ".")
    if platform == "macos":
        say("Для macOS дополнительно нужна ad-hoc подпись приложения (это делает install.sh).")
    say("Папка мода: " + str(mod_dir))
    return 0


def cmd_restore(platform, mod_dir, owner=None, app_override=None):
    asar, app_root, extra = find_app(platform, app_override)
    ensure_closed(platform, app_root, None)
    data, header, data_start, _ = read_asar(asar)
    pkg = json.loads(read_leaf_bytes(data, data_start, get_leaf(header, "package.json")).decode("utf-8"))
    version = str(pkg.get("version", "unknown"))
    backup_dir = mod_dir / "backup"
    backup_asar = backup_dir / ("app.asar." + version + ".orig")
    if not backup_asar.is_file():
        raise PatchError("Бэкап app.asar для версии " + version + " не найден. Переустановите Яндекс Музыку официально.")
    backup_data = backup_asar.read_bytes()
    backup_header, backup_start, backup_json = parse_asar_bytes(backup_data)
    orig_hash = sha256_hex(backup_json)
    tmp = asar.with_name(asar.name + ".ymrestore.tmp")
    with open(tmp, "wb") as handle:
        handle.write(backup_data)
        handle.flush()
        os.fsync(handle.fileno())
    shutil.copystat(asar, tmp)
    os.replace(tmp, asar)
    if platform == "macos":
        plist, fmt = load_plist(extra)
        integrity = plist.get("ElectronAsarIntegrity") or {}
        key = "Resources/app.asar" if "Resources/app.asar" in integrity else "resources/app.asar"
        integrity[key] = {"algorithm": "SHA256", "hash": orig_hash}
        plist["ElectronAsarIntegrity"] = integrity
        save_plist(extra, plist, fmt)
    say("Оригинальный app.asar восстановлен" + (" и хеш в Info.plist обновлён." if platform == "macos" else "."))
    if platform == "macos":
        say("Для macOS дополнительно нужна ad-hoc подпись приложения (это делает uninstall.sh).")
    return 0


def main():
    parser = argparse.ArgumentParser(description="Yandex Music Mod cross-platform patcher")
    parser.add_argument("command", choices=["install", "restore", "status"])
    parser.add_argument("--platform", choices=["linux", "macos"], required=True)
    parser.add_argument("--mod-dir", default=None)
    parser.add_argument("--owner", default=None)
    parser.add_argument("--app", default=None)
    args = parser.parse_args()
    mod_dir = Path(args.mod_dir).expanduser() if args.mod_dir else default_mod_dir(args.platform)
    try:
        if args.command == "status":
            cmd_status(args.platform, mod_dir, args.app)
        elif args.command == "restore":
            cmd_restore(args.platform, mod_dir, args.owner, args.app)
        else:
            cmd_install(args.platform, mod_dir, args.owner, args.app)
        return 0
    except PatchError as error:
        say("Ошибка: " + str(error))
        return 1
    except Exception as error:
        say("Непредвиденная ошибка: " + type(error).__name__ + ": " + str(error))
        return 1


if __name__ == "__main__":
    sys.exit(main())
