// CleanC Native.cs -- Win32 interop: dark titlebar, window messages, console attach,
// reparse point / junction helpers, recycle bin.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace CleanC
{
    public static class Native
    {
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        public static extern uint SHEmptyRecycleBin(IntPtr hwnd, string rootPath, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(int pid);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        public const int ATTACH_PARENT_PROCESS = -1;

        /// <summary>Attach stdout/stderr to the parent console so the CLI mode can print.</summary>
        public static bool AttachParentConsole()
        {
            if (!AttachConsole(ATTACH_PARENT_PROCESS)) return false;
            try
            {
                IntPtr hOut = GetStdHandle(-11);
                IntPtr hErr = GetStdHandle(-12);
                if (hOut != IntPtr.Zero && hOut != new IntPtr(-1))
                    Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
                if (hErr != IntPtr.Zero && hErr != new IntPtr(-1))
                    Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
            }
            catch { }
            return true;
        }

        // ---------------------------------------------------------------- reparse points

        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 1;
        private const uint FILE_SHARE_WRITE = 2;
        private const uint FILE_SHARE_DELETE = 4;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
        private const uint FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;
        private const uint FSCTL_GET_REPARSE_POINT = 0x000900A8;
        private const uint FSCTL_SET_REPARSE_POINT = 0x000900A4;
        private const uint IO_REPARSE_TAG_MOUNT_POINT = 0xA0000003;
        private const uint IO_REPARSE_TAG_SYMLINK = 0xA000000C;
        private static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(IntPtr h, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr h);

        public static bool IsReparse(string path)
        {
            try
            {
                FileAttributes a = File.GetAttributes(path);
                return (a & FileAttributes.ReparsePoint) != 0;
            }
            catch { return false; }
        }

        /// <summary>Read the target of a junction or symlink. Returns "" when not a link / unreadable.</summary>
        public static string GetLinkTarget(string path)
        {
            IntPtr h = INVALID_HANDLE_VALUE;
            try
            {
                h = CreateFile(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
                if (h == INVALID_HANDLE_VALUE) return "";
                byte[] buf = new byte[16 * 1024];
                int got;
                if (!DeviceIoControl(h, FSCTL_GET_REPARSE_POINT, null, 0, buf, buf.Length, out got, IntPtr.Zero)) return "";
                if (got < 8) return "";
                uint tag = BitConverter.ToUInt32(buf, 0);
                int baseOff = 8;
                int substOff, substLen;
                if (tag == IO_REPARSE_TAG_MOUNT_POINT)
                {
                    substOff = BitConverter.ToUInt16(buf, baseOff);
                    substLen = BitConverter.ToUInt16(buf, baseOff + 2);
                }
                else if (tag == IO_REPARSE_TAG_SYMLINK)
                {
                    substOff = BitConverter.ToUInt16(buf, baseOff + 4);
                    substLen = BitConverter.ToUInt16(buf, baseOff + 6);
                }
                else return "";
                int pathBase = (tag == IO_REPARSE_TAG_MOUNT_POINT) ? baseOff + 8 : baseOff + 12;
                int start = pathBase + substOff;
                if (substLen <= 0 || start < 0 || start + substLen > got) return "";
                string s = Encoding.Unicode.GetString(buf, start, substLen);
                if (s.StartsWith("\\??\\")) s = s.Substring(4);
                return s;
            }
            catch { return ""; }
            finally { if (h != INVALID_HANDLE_VALUE) CloseHandle(h); }
        }

        /// <summary>Create an NTFS junction at linkPath pointing to target (absolute path).</summary>
        public static bool CreateJunction(string linkPath, string target)
        {
            IntPtr h = INVALID_HANDLE_VALUE;
            try
            {
                Directory.CreateDirectory(linkPath);
                string subst = "\\??\\" + target;
                string print = target;
                byte[] substB = Encoding.Unicode.GetBytes(subst);
                byte[] printB = Encoding.Unicode.GetBytes(print);
                int substBytes = substB.Length;
                int printBytes = printB.Length;
                int dataLen = 8 + substBytes + printBytes + 4; // header(8) + path buffer (+ 2 nulls each)
                int total = 8 + dataLen;
                byte[] buf = new byte[total];
                Array.Copy(BitConverter.GetBytes(IO_REPARSE_TAG_MOUNT_POINT), 0, buf, 0, 4);
                Array.Copy(BitConverter.GetBytes((ushort)dataLen), 0, buf, 4, 2);
                Array.Copy(BitConverter.GetBytes((ushort)0), 0, buf, 6, 2);
                Array.Copy(BitConverter.GetBytes((ushort)0), 0, buf, 8, 2);
                Array.Copy(BitConverter.GetBytes((ushort)substBytes), 0, buf, 10, 2);
                Array.Copy(BitConverter.GetBytes((ushort)(substBytes + 2)), 0, buf, 12, 2);
                Array.Copy(BitConverter.GetBytes((ushort)printBytes), 0, buf, 14, 2);
                Array.Copy(substB, 0, buf, 16, substBytes);
                Array.Copy(printB, 0, buf, 16 + substBytes + 2, printBytes);
                h = CreateFile(linkPath, GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
                if (h == INVALID_HANDLE_VALUE) return false;
                int ret;
                return DeviceIoControl(h, FSCTL_SET_REPARSE_POINT, buf, total, null, 0, out ret, IntPtr.Zero);
            }
            catch { return false; }
            finally
            {
                if (h != INVALID_HANDLE_VALUE) CloseHandle(h);
                if (!IsJunctionNow(linkPath)) { }
            }
        }

        private static bool IsJunctionNow(string p)
        {
            try { return IsReparse(p); } catch { return false; }
        }
    }
}
