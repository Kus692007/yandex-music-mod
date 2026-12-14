#!/usr/bin/env bash
set -euo pipefail

DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

if [ "${EUID}" -ne 0 ]; then
  echo "Запустите удаление через sudo:"
  echo "  sudo ./uninstall.sh"
  exit 1
fi

REAL_USER="${SUDO_USER:-${USER}}"
REAL_HOME="$(dscl . -read "/Users/${REAL_USER}" NFSHomeDirectory 2>/dev/null | awk '{print $2}' || true)"
if [ -z "${REAL_HOME}" ]; then
  REAL_HOME="$(eval echo "~${REAL_USER}")"
fi

PYTHON_BIN="$(command -v python3 || true)"
if [ -z "${PYTHON_BIN}" ] && [ -x /opt/homebrew/bin/python3 ]; then
  PYTHON_BIN=/opt/homebrew/bin/python3
fi
if [ -z "${PYTHON_BIN}" ]; then
  echo "Не найден python3."
  exit 1
fi

if [ -n "${YM_APP:-}" ]; then
  APP="${YM_APP}"
else
  APP=""
  for candidate in \
    "/Applications/Яндекс Музыка.app" \
    "/Applications/Yandex Music.app" \
    "${REAL_HOME}/Applications/Яндекс Музыка.app" \
    "${REAL_HOME}/Applications/Yandex Music.app"; do
    if [ -d "${candidate}" ]; then
      APP="${candidate}"
      break
    fi
  done
fi

if [ -z "${APP}" ] || [ ! -d "${APP}" ]; then
  echo "Не найдено приложение Яндекс Музыка. Укажите YM_APP=..."
  exit 1
fi

"${PYTHON_BIN}" "${DIR}/patcher.py" restore \
  --platform macos \
  --mod-dir "${REAL_HOME}/Library/Application Support/YandexMusicMod" \
  --owner "${REAL_USER}" \
  --app "${APP}" \
  "$@"

codesign --force --deep --sign - "${APP}"
xattr -cr "${APP}" || true

echo
echo "Оригинальный app.asar восстановлен и приложение подписано ad-hoc."
