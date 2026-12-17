using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace DuckMe
{
    public static class ProcessUtil
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);

        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        static readonly ConcurrentDictionary<int, (string path, DateTime t)> _cache = new();

        public static string GetPath(int pid)
        {
            if (pid <= 0) return null;
            if (_cache.TryGetValue(pid, out var c) && (DateTime.UtcNow - c.t).TotalSeconds < 30) return c.path;
            string path = null;
            var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h != IntPtr.Zero)
            {
                try
                {
                    var sb = new StringBuilder(1024);
                    int size = sb.Capacity;
                    if (QueryFullProcessImageName(h, 0, sb, ref size)) path = sb.ToString(0, size);
                }
                finally { CloseHandle(h); }
            }
            if (path == null)
            {
                try { path = Process.GetProcessById(pid).ProcessName + ".exe"; } catch { }
            }
            _cache[pid] = (path, DateTime.UtcNow);
            return path;
        }

        public static string ExeKey(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            return System.IO.Path.GetFileName(path).ToLowerInvariant();
        }

        public static string FriendlyName(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && System.IO.File.Exists(path))
                {
                    var vi = FileVersionInfo.GetVersionInfo(path);
                    if (!string.IsNullOrWhiteSpace(vi.FileDescription)) return vi.FileDescription.Trim();
                    if (!string.IsNullOrWhiteSpace(vi.ProductName)) return vi.ProductName.Trim();
                }
            }
            catch { }
            return System.IO.Path.GetFileNameWithoutExtension(path ?? "?");
        }
    }
}
