using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace DesktopClock.Services
{
    public class StickyNoteItem
    {
        public string Id { get; set; }
        public string Content { get; set; }
        public string ThemeColorHex { get; set; }
        public string UpdatedText { get; set; }
    }

    public static class StickyNotesService
    {
        private const int SQLITE_OK = 0;
        private const int SQLITE_ROW = 100;
        private const int SQLITE_OPEN_READONLY = 0x00000001;

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr zVfs);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr db);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int nByte, out IntPtr stmt, IntPtr pzTail);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(IntPtr stmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(IntPtr stmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_text(IntPtr stmt, int iCol);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern long sqlite3_column_int64(IntPtr stmt, int iCol);

        private static readonly string PlumDbPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            @"Packages\Microsoft.MicrosoftStickyNotes_8wekyb3d8bbwe\LocalState\plum.sqlite");

        public static bool IsInstalled()
        {
            return File.Exists(PlumDbPath);
        }

        public static void OpenMicrosoftStickyNotes()
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = @"shell:AppsFolder\Microsoft.MicrosoftStickyNotes_8wekyb3d8bbwe!App",
                    UseShellExecute = true
                });
            }
            catch
            {
                // Ignore if Sticky Notes UWP package is unavailable.
            }
        }

        public static List<StickyNoteItem> LoadNotes()
        {
            var list = new List<StickyNoteItem>();
            if (!File.Exists(PlumDbPath))
            {
                return list;
            }

            string tempDir = Path.Combine(Path.GetTempPath(), "DesktopClockSticky_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
            string tempDb = Path.Combine(tempDir, "plum.sqlite");

            try
            {
                CopyWithReadShare(PlumDbPath, tempDb);
                CopyWithReadShare(PlumDbPath + "-wal", tempDb + "-wal");
                CopyWithReadShare(PlumDbPath + "-shm", tempDb + "-shm");

                IntPtr db;
                byte[] pathBytes = ToNullTerminatedUtf8(tempDb);
                if (sqlite3_open_v2(pathBytes, out db, SQLITE_OPEN_READONLY, IntPtr.Zero) != SQLITE_OK)
                {
                    if (db != IntPtr.Zero) sqlite3_close(db);
                    return list;
                }

                try
                {
                    string query = "SELECT Id, Text, Theme, UpdatedAt FROM Note WHERE (DeletedAt IS NULL OR DeletedAt = 0) ORDER BY UpdatedAt DESC";
                    byte[] sqlBytes = ToNullTerminatedUtf8(query);
                    IntPtr stmt;
                    if (sqlite3_prepare_v2(db, sqlBytes, -1, out stmt, IntPtr.Zero) == SQLITE_OK)
                    {
                        try
                        {
                            while (sqlite3_step(stmt) == SQLITE_ROW)
                            {
                                string id = ReadUtf8(stmt, 0);
                                string rawText = ReadUtf8(stmt, 1);
                                string theme = ReadUtf8(stmt, 2);
                                long updatedTicks = sqlite3_column_int64(stmt, 3);

                                string cleaned = CleanStickyText(rawText);
                                if (string.IsNullOrWhiteSpace(cleaned)) continue;

                                list.Add(new StickyNoteItem
                                {
                                    Id = id,
                                    Content = cleaned,
                                    ThemeColorHex = MapThemeColor(theme),
                                    UpdatedText = FormatTicks(updatedTicks)
                                });
                            }
                        }
                        finally
                        {
                            sqlite3_finalize(stmt);
                        }
                    }
                }
                finally
                {
                    sqlite3_close(db);
                }
            }
            catch
            {
                // Keep UI resilient if DB is unavailable.
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempDir))
                    {
                        Directory.Delete(tempDir, true);
                    }
                }
                catch { }
            }

            return list;
        }

        private static void CopyWithReadShare(string src, string dst)
        {
            if (!File.Exists(src)) return;
            using (var fsSrc = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var fsDst = new FileStream(dst, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fsSrc.CopyTo(fsDst);
            }
        }

        private static byte[] ToNullTerminatedUtf8(string s)
        {
            byte[] raw = Encoding.UTF8.GetBytes(s);
            byte[] res = new byte[raw.Length + 1];
            Buffer.BlockCopy(raw, 0, res, 0, raw.Length);
            res[raw.Length] = 0;
            return res;
        }

        private static string ReadUtf8(IntPtr stmt, int col)
        {
            IntPtr ptr = sqlite3_column_text(stmt, col);
            if (ptr == IntPtr.Zero) return "";

            int len = 0;
            while (Marshal.ReadByte(ptr, len) != 0) len++;
            if (len == 0) return "";

            byte[] buf = new byte[len];
            Marshal.Copy(ptr, buf, 0, len);
            return Encoding.UTF8.GetString(buf);
        }

        private static string CleanStickyText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string cleaned = Regex.Replace(raw, @"\\id=[0-9a-fA-F-]+\s*", "");
            cleaned = cleaned.Replace("\r\n", "\n").Trim();
            return cleaned;
        }

        private static string MapThemeColor(string theme)
        {
            if (string.Equals(theme, "Yellow", StringComparison.OrdinalIgnoreCase)) return "#FACC15";
            if (string.Equals(theme, "Green", StringComparison.OrdinalIgnoreCase)) return "#4ADE80";
            if (string.Equals(theme, "Pink", StringComparison.OrdinalIgnoreCase)) return "#F472B6";
            if (string.Equals(theme, "Purple", StringComparison.OrdinalIgnoreCase)) return "#C084FC";
            if (string.Equals(theme, "Blue", StringComparison.OrdinalIgnoreCase)) return "#38BDF8";
            if (string.Equals(theme, "Charcoal", StringComparison.OrdinalIgnoreCase)) return "#94A3B8";
            return "#38BDF8";
        }

        private static string FormatTicks(long ticks)
        {
            try
            {
                if (ticks <= 0) return "";
                DateTime dt = new DateTime(ticks, DateTimeKind.Utc).ToLocalTime();
                return dt.ToString("MM-dd HH:mm");
            }
            catch
            {
                return "";
            }
        }
    }
}
