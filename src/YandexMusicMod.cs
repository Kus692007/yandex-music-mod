using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

class PatchException : Exception
{
    public PatchException(string message) : base(message) { }
}

class AppInfo
{
    public string Dir;
    public string Asar;
    public string Exe;
}

class Leaf
{
    public string Path;
    public Dictionary<string, object> Meta;
}

class AsarArchive
{
    public byte[] Data;
    public Dictionary<string, object> Header;
    public int DataStart;
    public byte[] HeaderJson;
}

static class Program
{
    const string ModVersion = "1.2.0";
    const string MarkerStart = "/* YM-MOD START v1.2.0 */";
    const string MarkerEnd = "/* YM-MOD END */";
    const string AnyModMarker = "/* YM-MOD START";
    const string AsarEntryPrefix = "{\"file\":\"resources\\\\app.asar\",\"alg\":\"SHA256\",\"value\":\"";

    static readonly JavaScriptSerializer Json = CreateSerializer();

    static JavaScriptSerializer CreateSerializer()
    {
        JavaScriptSerializer serializer = new JavaScriptSerializer();
        serializer.MaxJsonLength = int.MaxValue;
        return serializer;
    }

    static string AppDataDir
    {
        get
        {
            string env = Environment.GetEnvironmentVariable("APPDATA");
            if (!string.IsNullOrEmpty(env)) return env;
            return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        }
    }

    static string LocalAppDataDir
    {
        get
        {
            string env = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (!string.IsNullOrEmpty(env)) return env;
            return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }
    }

    static string ModDir { get { return Path.Combine(AppDataDir, "YandexMusicMod"); } }
    static string BackupDir { get { return Path.Combine(ModDir, "backup"); } }
    static string ModExePath { get { return Path.Combine(ModDir, "YandexMusicMod.exe"); } }

    static string L(params string[] lines)
    {
        return string.Join("\n", lines);
    }

    static readonly string WebPrefsOld = L(
        "    autoplayPolicy: \"no-user-gesture-required\",",
        "    preload: path.join(__dirname, \"preload.js\")");

    static readonly string WebPrefsNew = L(
        "    autoplayPolicy: \"no-user-gesture-required\",",
        "    backgroundThrottling: true,",
        "    preload: path.join(__dirname, \"preload.js\")");

    static readonly string MenuOld = L(
        "  return electron.Menu.buildFromTemplate(template);",
        "};",
        "const updateTrayMenu = (window) => {");

    static readonly string MenuNew = L(
        "  if (typeof globalThis.__ymModAddMenuItems === \"function\") {",
        "    try {",
        "      globalThis.__ymModAddMenuItems(template, window);",
        "    } catch (error) {",
        "      console.error(\"YM-MOD menu error\", error);",
        "    }",
        "  }",
        "  return electron.Menu.buildFromTemplate(template);",
        "};",
        "const updateTrayMenu = (window) => {");

    static readonly string SchemesOld = L(
        "  electron.protocol.registerSchemesAsPrivileged([",
        "    {",
        "      scheme: serveOptions.protocol,",
        "      privileges: {",
        "        standard: true,",
        "        secure: true,",
        "        allowServiceWorkers: true,",
        "        supportFetchAPI: true,",
        "        corsEnabled: true",
        "      }",
        "    }",
        "  ]);");

    static readonly string SchemesNew = L(
        "  electron.protocol.registerSchemesAsPrivileged([",
        "    {",
        "      scheme: serveOptions.protocol,",
        "      privileges: {",
        "        standard: true,",
        "        secure: true,",
        "        allowServiceWorkers: true,",
        "        supportFetchAPI: true,",
        "        corsEnabled: true",
        "      }",
        "    },",
        "    {",
        "      scheme: \"ymmod\",",
        "      privileges: {",
        "        standard: true,",
        "        secure: true,",
        "        supportFetchAPI: true,",
        "        stream: true,",
        "        corsEnabled: true",
        "      }",
        "    }",
        "  ]);");

    static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
        }
        catch (Exception) { }

        string command = "install";
        string appDirOpt = null;
        string sourceDirOpt = null;
        if (args.Length > 0 && !args[0].StartsWith("--"))
        {
            command = args[0].ToLowerInvariant();
        }
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--app-dir" && i + 1 < args.Length) { appDirOpt = args[++i]; }
            else if (args[i] == "--source" && i + 1 < args.Length) { sourceDirOpt = args[++i]; }
        }

        try
        {
            if (command == "install") return CmdInstall(appDirOpt, sourceDirOpt);
            if (command == "restore" || command == "uninstall") return CmdRestore(appDirOpt);
            if (command == "status") return CmdStatus(appDirOpt);
            Console.WriteLine("Использование: YandexMusicMod.exe [install|restore|status] [--app-dir PATH] [--source DIR]");
            return 1;
        }
        catch (PatchException ex)
        {
            Console.WriteLine("Ошибка: " + ex.Message);
            return 1;
        }
        catch (Exception ex)
        {
            Console.WriteLine("Непредвиденная ошибка: " + ex.GetType().Name + ": " + ex.Message);
            return 1;
        }
    }

    // ------------------------------------------------------------------
    //  Locating the application
    // ------------------------------------------------------------------

    static AppInfo FindApp(string explicitDir)
    {
        List<string> candidates = new List<string>();
        if (!string.IsNullOrEmpty(explicitDir)) candidates.Add(explicitDir);
        string local = LocalAppDataDir;
        if (!string.IsNullOrEmpty(local))
        {
            candidates.Add(Path.Combine(local, "Programs", "YandexMusic"));
            candidates.Add(Path.Combine(local, "Programs", "Yandex Music"));
        }
        try
        {
            RegistryKey[] roots = new RegistryKey[] { Registry.CurrentUser, Registry.LocalMachine };
            string[] subPaths = new string[]
            {
                "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall",
                "Software\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall"
            };
            foreach (RegistryKey root in roots)
            {
                foreach (string sub in subPaths)
                {
                    try
                    {
                        using (RegistryKey key = root.OpenSubKey(sub))
                        {
                            if (key == null) continue;
                            foreach (string name in key.GetSubKeyNames())
                            {
                                try
                                {
                                    using (RegistryKey item = key.OpenSubKey(name))
                                    {
                                        if (item == null) continue;
                                        object displayObj = item.GetValue("DisplayName");
                                        string display = displayObj == null ? "" : displayObj.ToString();
                                        if (display.IndexOf("Музык", StringComparison.OrdinalIgnoreCase) < 0 &&
                                            display.IndexOf("Yandex Music", StringComparison.OrdinalIgnoreCase) < 0) continue;
                                        object uninstallObj = item.GetValue("UninstallString");
                                        if (uninstallObj == null) continue;
                                        string raw = uninstallObj.ToString().Trim();
                                        string exePath;
                                        if (raw.StartsWith("\""))
                                        {
                                            int endQuote = raw.IndexOf('"', 1);
                                            exePath = endQuote > 0 ? raw.Substring(1, endQuote - 1) : raw.Trim('"');
                                        }
                                        else
                                        {
                                            int space = raw.IndexOf(' ');
                                            exePath = space > 0 ? raw.Substring(0, space) : raw;
                                        }
                                        if (exePath.Length > 0) candidates.Add(Path.GetDirectoryName(exePath));
                                    }
                                }
                                catch (Exception) { }
                            }
                        }
                    }
                    catch (Exception) { }
                }
            }
        }
        catch (Exception) { }

        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string cand in candidates)
        {
            if (string.IsNullOrEmpty(cand)) continue;
            string dir;
            try { dir = Path.GetFullPath(cand); } catch (Exception) { continue; }
            if (!seen.Add(dir)) continue;
            string asar = Path.Combine(dir, "resources", "app.asar");
            if (!File.Exists(asar)) continue;
            string bestExe = null;
            long bestSize = -1;
            foreach (string file in Directory.GetFiles(dir, "*.exe"))
            {
                string low = Path.GetFileName(file).ToLowerInvariant();
                if (low.Contains("uninstall") || low == "elevate.exe" || low == "yandexmusicmod.exe") continue;
                long len = new FileInfo(file).Length;
                if (len > bestSize) { bestSize = len; bestExe = file; }
            }
            if (bestExe == null) continue;
            AppInfo info = new AppInfo();
            info.Dir = dir;
            info.Asar = asar;
            info.Exe = bestExe;
            return info;
        }
        throw new PatchException(
            "Не найдена установленная Яндекс Музыка (resources/app.asar + exe).\n" +
            "Укажите папку вручную: YandexMusicMod.exe install --app-dir \"C:\\...\\YandexMusic\"");
    }

    static bool IsAppRunning(string appDir)
    {
        string prefix = Path.GetFullPath(appDir).TrimEnd('\\') + "\\";
        foreach (Process process in Process.GetProcesses())
        {
            try
            {
                string file = process.MainModule.FileName;
                if (!string.IsNullOrEmpty(file) && file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            catch (Exception) { }
            finally { process.Dispose(); }
        }
        return false;
    }

    static void EnsureAppClosed(string appDir)
    {
        if (IsAppRunning(appDir))
        {
            throw new PatchException(
                "Яндекс Музыка сейчас запущена.\n" +
                "Полностью закройте её (правый клик по иконке в трее → «Закрыть приложение»)\n" +
                "и запустите установку снова.");
        }
    }

    // ------------------------------------------------------------------
    //  Hashing and ASAR helpers
    // ------------------------------------------------------------------

    static string Sha256Hex(byte[] data)
    {
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(data);
            StringBuilder sb = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }
    }

    static uint ReadUInt32(byte[] data, int offset)
    {
        return (uint)(data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24));
    }

    static void WriteUInt32(Stream stream, uint value)
    {
        stream.WriteByte((byte)(value & 0xFF));
        stream.WriteByte((byte)((value >> 8) & 0xFF));
        stream.WriteByte((byte)((value >> 16) & 0xFF));
        stream.WriteByte((byte)((value >> 24) & 0xFF));
    }

    static AsarArchive ReadAsar(byte[] data)
    {
        if (data.Length < 16) throw new PatchException("app.asar повреждён (слишком маленький файл)");
        uint a = ReadUInt32(data, 0);
        uint headerPickleSize = ReadUInt32(data, 4);
        uint payloadSize = ReadUInt32(data, 8);
        uint jsonLen = ReadUInt32(data, 12);
        if (a != 4) throw new PatchException("app.asar имеет неожиданный формат (size pickle)");
        if (headerPickleSize < 8 || (long)headerPickleSize > data.Length - 8) throw new PatchException("app.asar имеет неожиданный размер заголовка");
        if ((long)jsonLen > (long)headerPickleSize - 8) throw new PatchException("app.asar имеет неожиданную длину JSON-заголовка");
        byte[] headerJson = new byte[(int)jsonLen];
        Buffer.BlockCopy(data, 16, headerJson, 0, (int)jsonLen);
        object parsed = Json.DeserializeObject(Encoding.UTF8.GetString(headerJson));
        Dictionary<string, object> header = parsed as Dictionary<string, object>;
        if (header == null) throw new PatchException("app.asar имеет неожиданный JSON-заголовок");
        AsarArchive archive = new AsarArchive();
        archive.Data = data;
        archive.Header = header;
        archive.HeaderJson = headerJson;
        archive.DataStart = 8 + (int)headerPickleSize;
        return archive;
    }

    static Dictionary<string, object> GetLeaf(Dictionary<string, object> header, string filePath)
    {
        Dictionary<string, object> node = header;
        string[] parts = filePath.Split('/');
        for (int i = 0; i < parts.Length - 1; i++)
        {
            Dictionary<string, object> files = (Dictionary<string, object>)node["files"];
            node = (Dictionary<string, object>)files[parts[i]];
        }
        Dictionary<string, object> leafFiles = (Dictionary<string, object>)node["files"];
        return (Dictionary<string, object>)leafFiles[parts[parts.Length - 1]];
    }

    static byte[] ReadLeafBytes(byte[] data, int dataStart, Dictionary<string, object> meta)
    {
        if (meta.ContainsKey("unpacked") || meta.ContainsKey("link"))
        {
            throw new PatchException("Файл распакован вне app.asar — этот формат не поддерживается");
        }
        long offset = Convert.ToInt64(meta["offset"]);
        int size = Convert.ToInt32(meta["size"]);
        byte[] result = new byte[size];
        Buffer.BlockCopy(data, dataStart + (int)offset, result, 0, size);
        return result;
    }

    static void CollectLeaves(Dictionary<string, object> container, string prefix, List<Leaf> leaves)
    {
        Dictionary<string, object> files = (Dictionary<string, object>)container["files"];
        foreach (KeyValuePair<string, object> kv in files)
        {
            string path = prefix.Length == 0 ? kv.Key : prefix + "/" + kv.Key;
            Dictionary<string, object> meta = (Dictionary<string, object>)kv.Value;
            if (meta.ContainsKey("files"))
            {
                CollectLeaves(meta, path, leaves);
            }
            else
            {
                Leaf leaf = new Leaf();
                leaf.Path = path;
                leaf.Meta = meta;
                leaves.Add(leaf);
            }
        }
    }

    static string GetAsarVersion(AsarArchive archive)
    {
        Dictionary<string, object> meta = GetLeaf(archive.Header, "package.json");
        byte[] bytes = ReadLeafBytes(archive.Data, archive.DataStart, meta);
        Dictionary<string, object> pkg = (Dictionary<string, object>)Json.DeserializeObject(Encoding.UTF8.GetString(bytes));
        object value = pkg["version"];
        return value == null ? "unknown" : value.ToString();
    }

    static string[] ComputeBlocks(byte[] blob, int blockSize)
    {
        List<string> blocks = new List<string>();
        for (int offset = 0; offset < blob.Length; offset += blockSize)
        {
            int len = Math.Min(blockSize, blob.Length - offset);
            byte[] chunk = new byte[len];
            Buffer.BlockCopy(blob, offset, chunk, 0, len);
            blocks.Add(Sha256Hex(chunk));
        }
        return blocks.ToArray();
    }

    static byte[] BuildAsar(AsarArchive baseArchive, byte[] newIndexBytes, out string newHeaderHash)
    {
        List<Leaf> leaves = new List<Leaf>();
        CollectLeaves(baseArchive.Header, "", leaves);
        List<byte[]> blobs = new List<byte[]>(leaves.Count);
        for (int i = 0; i < leaves.Count; i++)
        {
            Leaf leaf = leaves[i];
            if (leaf.Meta.ContainsKey("unpacked") || leaf.Meta.ContainsKey("link"))
            {
                blobs.Add(null);
                continue;
            }
            byte[] blob = leaf.Path == "index.js"
                ? newIndexBytes
                : ReadLeafBytes(baseArchive.Data, baseArchive.DataStart, leaf.Meta);
            blobs.Add(blob);
        }

        long offset = 0;
        for (int i = 0; i < leaves.Count; i++)
        {
            Leaf leaf = leaves[i];
            byte[] blob = blobs[i];
            if (blob == null) continue;
            leaf.Meta["size"] = blob.Length;
            leaf.Meta["offset"] = offset.ToString();
            if (leaf.Path == "index.js" && leaf.Meta.ContainsKey("integrity"))
            {
                Dictionary<string, object> integrity = (Dictionary<string, object>)leaf.Meta["integrity"];
                int blockSize = integrity.ContainsKey("blockSize") ? Convert.ToInt32(integrity["blockSize"]) : 4194304;
                integrity["algorithm"] = "SHA256";
                integrity["hash"] = Sha256Hex(blob);
                integrity["blockSize"] = blockSize;
                integrity["blocks"] = ComputeBlocks(blob, blockSize);
            }
            offset += blob.Length;
        }

        string headerJsonString = Json.Serialize(baseArchive.Header);
        byte[] headerJson = Encoding.UTF8.GetBytes(headerJsonString);
        newHeaderHash = Sha256Hex(headerJson);
        int pad = (4 - (headerJson.Length % 4)) % 4;
        int payloadSize = 4 + headerJson.Length + pad;
        int headerPickleSize = payloadSize + 4;

        using (MemoryStream ms = new MemoryStream())
        {
            WriteUInt32(ms, 4);
            WriteUInt32(ms, (uint)headerPickleSize);
            WriteUInt32(ms, (uint)payloadSize);
            WriteUInt32(ms, (uint)headerJson.Length);
            ms.Write(headerJson, 0, headerJson.Length);
            if (pad > 0) ms.Write(new byte[pad], 0, pad);
            for (int i = 0; i < leaves.Count; i++)
            {
                byte[] blob = blobs[i];
                if (blob == null) continue;
                ms.Write(blob, 0, blob.Length);
            }
            return ms.ToArray();
        }
    }

    static string PatchIndexText(string indexText, string runtimeText)
    {
        if (indexText.Contains(MarkerStart) && indexText.Contains(MarkerEnd))
        {
            throw new PatchException("ALREADY_PATCHED");
        }
        string text = indexText;
        text = ReplaceOnce(text, WebPrefsOld, WebPrefsNew, "webPreferences");
        text = ReplaceOnce(text, MenuOld, MenuNew, "tray menu");
        text = ReplaceOnce(text, SchemesOld, SchemesNew, "custom scheme");
        return text.TrimEnd('\n') + "\n\n" + runtimeText.Replace("\r\n", "\n").TrimEnd('\n') + "\n";
    }

    static string ReplaceOnce(string text, string oldValue, string newValue, string label)
    {
        int first = text.IndexOf(oldValue, StringComparison.Ordinal);
        if (first < 0) throw new PatchException("Не найден подходящий фрагмент кода (" + label + "). Похоже, версия приложения изменилась и пока не поддерживается.");
        int second = text.IndexOf(oldValue, first + oldValue.Length, StringComparison.Ordinal);
        if (second >= 0) throw new PatchException("Неоднозначный фрагмент кода (" + label + "). Версия приложения не поддерживается.");
        return text.Substring(0, first) + newValue + text.Substring(first + oldValue.Length);
    }

    // ------------------------------------------------------------------
    //  EXE integrity resource
    // ------------------------------------------------------------------

    static int FindBytes(byte[] haystack, byte[] needle, int startIndex)
    {
        if (needle.Length == 0) return -1;
        byte first = needle[0];
        int last = haystack.Length - needle.Length;
        for (int i = startIndex; i <= last; i++)
        {
            if (haystack[i] != first) continue;
            int j = 1;
            while (j < needle.Length && haystack[i + j] == needle[j]) j++;
            if (j == needle.Length) return i;
        }
        return -1;
    }

    static bool IsLowerHex(string value)
    {
        if (value.Length != 64) return false;
        foreach (char c in value)
        {
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
        }
        return true;
    }

    static int FindExeHashOffset(byte[] exeData, out string currentHash)
    {
        byte[] prefix = Encoding.ASCII.GetBytes(AsarEntryPrefix);
        int idx = FindBytes(exeData, prefix, 0);
        if (idx < 0)
        {
            throw new PatchException(
                "В exe не найден ресурс INTEGRITY Electron (ASAR integrity). " +
                "Эта версия приложения пока не поддерживается.");
        }
        int start = idx + prefix.Length;
        if (start + 66 > exeData.Length) throw new PatchException("Ресурс INTEGRITY в exe имеет неожиданный формат");
        currentHash = Encoding.ASCII.GetString(exeData, start, 64);
        if (!IsLowerHex(currentHash) || exeData[start + 64] != (byte)'"' || exeData[start + 65] != (byte)'}')
        {
            throw new PatchException("Ресурс INTEGRITY в exe имеет неожиданный формат");
        }
        byte[] nextPrefix = Encoding.ASCII.GetBytes("{\"file\":\"resources");
        int next = FindBytes(exeData, nextPrefix, start);
        if (next >= 0) throw new PatchException("В exe найдено несколько записей INTEGRITY для app.asar — не поддерживается");
        return start;
    }

    static byte[] PatchExeHash(byte[] exeData, string expectedCurrentHash, string newHash)
    {
        string currentHash;
        int start = FindExeHashOffset(exeData, out currentHash);
        if (currentHash != expectedCurrentHash)
        {
            throw new PatchException(
                "Хеш app.asar в exe не совпадает с ожидаемым (" +
                currentHash.Substring(0, 12) + "… вместо " + expectedCurrentHash.Substring(0, 12) + "…).\n" +
                "Возможно, приложение обновлялось или уже патчилось. Переустановите Яндекс Музыку официальным установщиком.");
        }
        byte[] copy = (byte[])exeData.Clone();
        byte[] hashBytes = Encoding.ASCII.GetBytes(newHash);
        Buffer.BlockCopy(hashBytes, 0, copy, start, 64);
        return copy;
    }

    // ------------------------------------------------------------------
    //  Backup helpers
    // ------------------------------------------------------------------

    static string BackupAsarPath(string version)
    {
        return Path.Combine(BackupDir, "app.asar." + version + ".orig");
    }

    static string BackupMetaPath(string version)
    {
        return Path.Combine(BackupDir, "exe_hash." + version + ".json");
    }

    static void PruneBackups(int keep)
    {
        try
        {
            if (!Directory.Exists(BackupDir)) return;
            string[] files = Directory.GetFiles(BackupDir, "app.asar.*.orig");
            Array.Sort(files, delegate(string a, string b) { return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)); });
            HashSet<string> keepVersions = new HashSet<string>();
            for (int i = 0; i < files.Length && i < keep; i++)
            {
                string name = Path.GetFileName(files[i]);
                if (name.StartsWith("app.asar.") && name.EndsWith(".orig"))
                {
                    keepVersions.Add(name.Substring("app.asar.".Length, name.Length - "app.asar.".Length - ".orig".Length));
                }
            }
            for (int i = keep; i < files.Length; i++)
            {
                try { File.Delete(files[i]); } catch (Exception) { }
            }
            foreach (string meta in Directory.GetFiles(BackupDir, "exe_hash.*.json"))
            {
                string name = Path.GetFileName(meta);
                string version = name.Substring("exe_hash.".Length, name.Length - "exe_hash.".Length - ".json".Length);
                if (!keepVersions.Contains(version))
                {
                    try { File.Delete(meta); } catch (Exception) { }
                }
            }
        }
        catch (Exception) { }
    }

    // ------------------------------------------------------------------
    //  Companion files in %APPDATA%\YandexMusicMod
    // ------------------------------------------------------------------

    static void CopyIfDifferent(string source, string destination)
    {
        if (!File.Exists(source)) return;
        string srcFull = Path.GetFullPath(source);
        string dstFull = Path.GetFullPath(destination);
        if (string.Equals(srcFull, dstFull, StringComparison.OrdinalIgnoreCase)) return;
        File.Copy(srcFull, dstFull, true);
    }

    static void WriteTextFile(string path, string text)
    {
        File.WriteAllText(path, text, new UTF8Encoding(false));
    }

    static void WriteBat(string path, string command)
    {
        string content =
            "@echo off\r\n" +
            "chcp 65001 >nul\r\n" +
            "title Yandex Music Mod - " + command + "\r\n" +
            "cd /d \"%~dp0\"\r\n" +
            "\"%~dp0YandexMusicMod.exe\" " + command + " %*\r\n" +
            "echo.\r\n" +
            "pause\r\n";
        File.WriteAllText(path, content, new UTF8Encoding(false));
    }

    static void CopyCompanions(string sourceDir)
    {
        Directory.CreateDirectory(ModDir);
        Directory.CreateDirectory(Path.Combine(ModDir, "backgrounds"));
        string[] names = new string[] { "runtime.js", "ui.js", "ui.css", "README.txt" };
        foreach (string name in names)
        {
            string src = Path.Combine(sourceDir, name);
            string dst = Path.Combine(ModDir, name);
            if (File.Exists(src))
            {
                CopyIfDifferent(src, dst);
            }
            else if (!File.Exists(dst) && (name == "runtime.js" || name == "ui.js" || name == "ui.css"))
            {
                Console.WriteLine("Предупреждение: рядом с установщиком нет файла " + name);
            }
        }
        string cfgSrc = Path.Combine(sourceDir, "config.json");
        string cfgDst = Path.Combine(ModDir, "config.json");
        if (!File.Exists(cfgDst) && File.Exists(cfgSrc))
        {
            CopyIfDifferent(cfgSrc, cfgDst);
        }
        string bgSrc = Path.Combine(sourceDir, "backgrounds", "default.jpg");
        string bgDst = Path.Combine(ModDir, "backgrounds", "default.jpg");
        if (File.Exists(bgSrc) && !File.Exists(bgDst))
        {
            CopyIfDifferent(bgSrc, bgDst);
        }
        try
        {
            string self = Process.GetCurrentProcess().MainModule.FileName;
            CopyIfDifferent(self, ModExePath);
        }
        catch (Exception) { }
        WriteBat(Path.Combine(ModDir, "install.bat"), "install");
        WriteBat(Path.Combine(ModDir, "uninstall.bat"), "restore");
        WriteBat(Path.Combine(ModDir, "status.bat"), "status");
    }

    // ------------------------------------------------------------------
    //  Commands
    // ------------------------------------------------------------------

    static int CmdStatus(string appDirOpt)
    {
        AppInfo app = FindApp(appDirOpt);
        byte[] asarBytes = File.ReadAllBytes(app.Asar);
        AsarArchive archive = ReadAsar(asarBytes);
        string version = GetAsarVersion(archive);
        string indexText = Encoding.UTF8.GetString(ReadLeafBytes(asarBytes, archive.DataStart, GetLeaf(archive.Header, "index.js")));
        bool patched = indexText.Contains(MarkerStart) && indexText.Contains(MarkerEnd);
        string headerHash = Sha256Hex(archive.HeaderJson);
        string exeHash = "?";
        bool integrityOk = false;
        try
        {
            byte[] exeBytes = File.ReadAllBytes(app.Exe);
            FindExeHashOffset(exeBytes, out exeHash);
            integrityOk = (exeHash == headerHash);
        }
        catch (Exception) { }
        Console.WriteLine("Приложение: " + app.Dir);
        Console.WriteLine("Версия: " + version);
        Console.WriteLine("Мод: " + (patched ? "установлен (v" + ModVersion + ")" : "не установлен"));
        Console.WriteLine("Целостность asar/exe: " + (integrityOk ? "OK" : "НЕ СОВПАДАЕТ"));
        string[] backups = Directory.Exists(BackupDir) ? Directory.GetFiles(BackupDir, "app.asar.*.orig") : new string[0];
        if (backups.Length > 0)
        {
            List<string> names = new List<string>();
            foreach (string b in backups) names.Add(Path.GetFileName(b));
            Console.WriteLine("Бэкапы: " + string.Join(", ", names.ToArray()));
        }
        else
        {
            Console.WriteLine("Бэкапы: нет");
        }
        Console.WriteLine("Папка мода: " + ModDir);
        return 0;
    }

    static int CmdInstall(string appDirOpt, string sourceDirOpt)
    {
        string sourceDir = string.IsNullOrEmpty(sourceDirOpt) ? AppDomain.CurrentDomain.BaseDirectory : sourceDirOpt;
        CopyCompanions(sourceDir);
        AppInfo app = FindApp(appDirOpt);
        EnsureAppClosed(app.Dir);

        string runtimePath = Path.Combine(ModDir, "runtime.js");
        if (!File.Exists(runtimePath)) throw new PatchException("Не найден runtime.js в " + ModDir);
        string runtimeText = File.ReadAllText(runtimePath, Encoding.UTF8);

        byte[] currentAsar = File.ReadAllBytes(app.Asar);
        AsarArchive curArc = ReadAsar(currentAsar);
        string version = GetAsarVersion(curArc);
        string curHeaderHash = Sha256Hex(curArc.HeaderJson);
        byte[] currentExe = File.ReadAllBytes(app.Exe);
        string curExeHash;
        FindExeHashOffset(currentExe, out curExeHash);
        string curIndexText = Encoding.UTF8.GetString(ReadLeafBytes(currentAsar, curArc.DataStart, GetLeaf(curArc.Header, "index.js")));

        bool alreadyPatched = curIndexText.Contains(AnyModMarker);
        byte[] baseAsar;
        AsarArchive baseArc;
        if (alreadyPatched)
        {
            bool sameMarker = curIndexText.Contains(MarkerStart) && curIndexText.Contains(MarkerEnd);
            if (sameMarker && curExeHash == curHeaderHash)
            {
                Console.WriteLine("Мод уже установлен в Яндекс Музыке " + version + ". Файлы мода обновлены.");
                Console.WriteLine("Папка мода: " + ModDir);
                return 0;
            }
            string backupPath = BackupAsarPath(version);
            if (!File.Exists(backupPath))
            {
                throw new PatchException(
                    "В приложении уже установлена другая версия мода, а оригинальный app.asar в бэкапе не найден.\n" +
                    "Запустите restore; если не поможет — переустановите Яндекс Музыку официальным установщиком.");
            }
            baseAsar = File.ReadAllBytes(backupPath);
            baseArc = ReadAsar(baseAsar);
            if (GetAsarVersion(baseArc) != version)
            {
                throw new PatchException("Бэкап app.asar от другой версии приложения. Переустановите Яндекс Музыку.");
            }
            string baseHeaderHash = Sha256Hex(baseArc.HeaderJson);
            if (curExeHash != curHeaderHash && curExeHash != baseHeaderHash)
            {
                throw new PatchException("Хеш app.asar в exe не совпадает ни с текущим asar, ни с бэкапом. Переустановите Яндекс Музыку.");
            }
        }
        else
        {
            if (curExeHash != curHeaderHash)
            {
                throw new PatchException(
                    "Хеш app.asar в exe не совпадает с оригинальным заголовком asar (" +
                    curExeHash.Substring(0, 12) + "… вместо " + curHeaderHash.Substring(0, 12) + "…).\n" +
                    "Запустите restore; если не поможет — переустановите Яндекс Музыку официальным установщиком.");
            }
            baseAsar = currentAsar;
            baseArc = curArc;
        }

        string baseHeaderHashFinal = Sha256Hex(baseArc.HeaderJson);
        Directory.CreateDirectory(BackupDir);
        string bakAsar = BackupAsarPath(version);
        if (!File.Exists(bakAsar))
        {
            File.WriteAllBytes(bakAsar, baseAsar);
            Console.WriteLine("Создан бэкап оригинала: " + bakAsar);
        }
        string bakMeta = BackupMetaPath(version);
        if (!File.Exists(bakMeta))
        {
            Dictionary<string, object> meta = new Dictionary<string, object>();
            meta["original_hash"] = baseHeaderHashFinal;
            meta["exe_name"] = Path.GetFileName(app.Exe);
            WriteTextFile(bakMeta, Json.Serialize(meta) + "\n");
        }
        PruneBackups(2);

        string baseIndexText = Encoding.UTF8.GetString(ReadLeafBytes(baseAsar, baseArc.DataStart, GetLeaf(baseArc.Header, "index.js")));
        string patchedIndexText;
        try
        {
            patchedIndexText = PatchIndexText(baseIndexText, runtimeText);
        }
        catch (PatchException ex)
        {
            if (ex.Message == "ALREADY_PATCHED")
            {
                Console.WriteLine("Мод уже установлен в Яндекс Музыке " + version + ".");
                return 0;
            }
            throw;
        }
        byte[] newIndexBytes = Encoding.UTF8.GetBytes(patchedIndexText);
        string newHeaderHash;
        byte[] newAsar = BuildAsar(baseArc, newIndexBytes, out newHeaderHash);
        byte[] newExe = PatchExeHash(currentExe, curExeHash, newHeaderHash);

        // Self-check built archive and exe
        AsarArchive checkArc = ReadAsar(newAsar);
        if (Sha256Hex(checkArc.HeaderJson) != newHeaderHash) throw new PatchException("Самопроверка нового app.asar не пройдена");
        string checkIndex = Encoding.UTF8.GetString(ReadLeafBytes(newAsar, checkArc.DataStart, GetLeaf(checkArc.Header, "index.js")));
        if (!checkIndex.Contains(MarkerStart) || !checkIndex.Contains(MarkerEnd) || !checkIndex.Contains("backgroundThrottling: true"))
        {
            throw new PatchException("Самопроверка нового app.asar не пройдена (код мода)");
        }
        string checkExeHash;
        FindExeHashOffset(newExe, out checkExeHash);
        if (checkExeHash != newHeaderHash) throw new PatchException("Самопроверка нового exe не пройдена");

        string asarTmp = app.Asar + ".ymmod.tmp";
        string exeTmp = app.Exe + ".ymmod.tmp";
        try
        {
            File.WriteAllBytes(asarTmp, newAsar);
            File.WriteAllBytes(exeTmp, newExe);
            File.Replace(asarTmp, app.Asar, null);
            try
            {
                File.Replace(exeTmp, app.Exe, null);
            }
            catch (Exception)
            {
                try { File.Copy(bakAsar, app.Asar, true); } catch (Exception) { }
                throw;
            }
        }
        finally
        {
            try { if (File.Exists(asarTmp)) File.Delete(asarTmp); } catch (Exception) { }
            try { if (File.Exists(exeTmp)) File.Delete(exeTmp); } catch (Exception) { }
        }

        Console.WriteLine("Готово: мод установлен в Яндекс Музыку " + version + ".");
        Console.WriteLine("Запустите приложение. Настройки — кнопка «Настройки мода» внизу слева или меню в трее.");
        Console.WriteLine("Папка мода: " + ModDir);
        return 0;
    }

    static int CmdRestore(string appDirOpt)
    {
        AppInfo app = FindApp(appDirOpt);
        EnsureAppClosed(app.Dir);
        if (!Directory.Exists(BackupDir))
        {
            throw new PatchException("Бэкапы не найдены — восстанавливать нечего.");
        }
        string[] backups = Directory.GetFiles(BackupDir, "app.asar.*.orig");
        if (backups.Length == 0) throw new PatchException("Бэкапы не найдены — восстанавливать нечего.");
        Array.Sort(backups, delegate(string a, string b) { return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)); });

        byte[] currentAsar = File.ReadAllBytes(app.Asar);
        AsarArchive curArc = ReadAsar(currentAsar);
        string version = GetAsarVersion(curArc);
        string chosen = null;
        foreach (string b in backups)
        {
            if (Path.GetFileName(b) == "app.asar." + version + ".orig") { chosen = b; break; }
        }
        if (chosen == null)
        {
            chosen = backups[0];
            Console.WriteLine("Внимание: бэкап от другой версии (" + Path.GetFileName(chosen) + "); восстановление может не подойти.");
        }
        byte[] backupAsar = File.ReadAllBytes(chosen);
        AsarArchive backupArc = ReadAsar(backupAsar);
        string origHash = Sha256Hex(backupArc.HeaderJson);
        byte[] exeData = File.ReadAllBytes(app.Exe);
        string curExeHash;
        FindExeHashOffset(exeData, out curExeHash);
        byte[] newExe;
        if (curExeHash != origHash)
        {
            newExe = PatchExeHash(exeData, curExeHash, origHash);
        }
        else
        {
            newExe = exeData;
        }

        string asarTmp = app.Asar + ".ymrestore.tmp";
        string exeTmp = app.Exe + ".ymrestore.tmp";
        try
        {
            File.WriteAllBytes(asarTmp, backupAsar);
            if (newExe != exeData) File.WriteAllBytes(exeTmp, newExe);
            File.Replace(asarTmp, app.Asar, null);
            if (newExe != exeData) File.Replace(exeTmp, app.Exe, null);
        }
        finally
        {
            try { if (File.Exists(asarTmp)) File.Delete(asarTmp); } catch (Exception) { }
            try { if (File.Exists(exeTmp)) File.Delete(exeTmp); } catch (Exception) { }
        }
        Console.WriteLine("Оригинальные app.asar и exe восстановлены (бэкап " + Path.GetFileName(chosen) + ").");
        return 0;
    }
}
