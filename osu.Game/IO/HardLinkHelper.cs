// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using Microsoft.Win32.SafeHandles;
using osu.Framework;

namespace osu.Game.IO
{
    internal static class HardLinkHelper
    {
        public static bool CheckAvailability(string testDestinationPath, string testSourcePath)
        {
            // For simplicity, only support desktop operating systems for now.
            if (!RuntimeInfo.IsDesktop)
                return false;

            const string test_filename = "_hard_link_test";

            testDestinationPath = Path.Combine(testDestinationPath, test_filename);
            testSourcePath = Path.Combine(testSourcePath, test_filename);

            cleanupFiles();

            try
            {
                File.WriteAllText(testSourcePath, string.Empty);

                // Test availability by creating an arbitrary hard link between the source and destination paths.
                return TryCreateHardLink(testDestinationPath, testSourcePath);
            }
            catch
            {
                return false;
            }
            finally
            {
                cleanupFiles();
            }

            void cleanupFiles()
            {
                try
                {
                    File.Delete(testDestinationPath);
                    File.Delete(testSourcePath);
                }
                catch
                {
                }
            }
        }

        /// <summary>
        /// Attempts to create a hard link from <paramref name="sourcePath"/> to <paramref name="destinationPath"/>,
        /// using platform-specific native methods.
        /// </summary>
        /// <remarks>
        /// Hard links are only available on desktop platforms.
        /// </remarks>
        /// <returns>Whether the hard link was successfully created.</returns>
        public static bool TryCreateHardLink(string destinationPath, string sourcePath)
        {
            switch (RuntimeInfo.OS)
            {
                case RuntimeInfo.Platform.Windows:
                    return CreateHardLink(destinationPath, sourcePath, IntPtr.Zero);

                case RuntimeInfo.Platform.Linux:
                case RuntimeInfo.Platform.macOS:
                    return link(sourcePath, destinationPath) == 0;

                default:
                    return false;
            }
        }

        // For future use (to detect if a file is a hard link with other references existing on disk).
        public static int GetFileLinkCount(string filePath)
        {
            int result = 0;

            switch (RuntimeInfo.OS)
            {
                case RuntimeInfo.Platform.Windows:
                    SafeFileHandle handle = CreateFile(filePath, FileAccess.Read, FileShare.Read, IntPtr.Zero, FileMode.Open, FileAttributes.Archive, IntPtr.Zero);

                    ByHandleFileInformation fileInfo;

                    if (GetFileInformationByHandle(handle, out fileInfo))
                        result = (int)fileInfo.NumberOfLinks;
                    CloseHandle(handle);
                    break;

                case RuntimeInfo.Platform.Linux:
                case RuntimeInfo.Platform.macOS:
                    result = getUnixFileLinkCount(filePath);
                    break;
            }

            return result;
        }

        #region Windows native methods

        [DllImport("Kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern SafeFileHandle CreateFile(
            string lpFileName,
            [MarshalAs(UnmanagedType.U4)] FileAccess dwDesiredAccess,
            [MarshalAs(UnmanagedType.U4)] FileShare dwShareMode,
            IntPtr lpSecurityAttributes,
            [MarshalAs(UnmanagedType.U4)] FileMode dwCreationDisposition,
            [MarshalAs(UnmanagedType.U4)] FileAttributes dwFlagsAndAttributes,
            IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out ByHandleFileInformation lpFileInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(SafeHandle hObject);

        [StructLayout(LayoutKind.Sequential)]
        private struct ByHandleFileInformation
        {
            public readonly uint FileAttributes;
            public readonly FILETIME CreationTime;
            public readonly FILETIME LastAccessTime;
            public readonly FILETIME LastWriteTime;
            public readonly uint VolumeSerialNumber;
            public readonly uint FileSizeHigh;
            public readonly uint FileSizeLow;
            public readonly uint NumberOfLinks;
            public readonly uint FileIndexHigh;
            public readonly uint FileIndexLow;
        }

        #endregion

        #region Linux native methods

#pragma warning disable IDE1006 // Naming rule violation

        [DllImport("libc", SetLastError = true)]
        public static extern int link(string oldpath, string newpath);

        [DllImport("libc", EntryPoint = "stat", SetLastError = true)]
        private static extern int stat_unix(string pathname, [Out] byte[] statbuf);

        [DllImport("libc", EntryPoint = "__xstat", SetLastError = true)]
        private static extern int xstat_linux(int ver, string pathname, [Out] byte[] statbuf);

        [DllImport("libc", EntryPoint = "stat$INODE64", SetLastError = true)]
        private static extern int stat_macos_x64(string pathname, [Out] byte[] statbuf);

        /// <summary>
        /// Reads <c>st_nlink</c> into a 256-byte buffer (larger than every Unix <c>struct stat</c>: Linux x64 is 144 B,
        /// Linux arm64 is 128 B, macOS <c>__DARWIN_STRUCT_STAT64</c> is 144 B) so <c>stat(2)</c> can never overflow
        /// the caller's stack frame, and extracts <c>st_nlink</c> at the exact platform ABI offset.
        /// </summary>
        private static int getUnixFileLinkCount(string filePath)
        {
            byte[] buf = new byte[256];

            try
            {
                if (RuntimeInfo.OS == RuntimeInfo.Platform.macOS)
                {
                    int rc = RuntimeInformation.ProcessArchitecture == Architecture.X64
                        ? stat_macos_x64(filePath, buf)
                        : stat_unix(filePath, buf);

                    return rc == 0 ? BitConverter.ToUInt16(buf, 6) : 0;
                }

                int linuxRc;

                try
                {
                    linuxRc = stat_unix(filePath, buf);
                }
                catch (EntryPointNotFoundException)
                {
                    // Legacy glibc (< 2.33): _STAT_VER_LINUX = 1 on x86_64, _STAT_VER_KERNEL = 0 on arm64.
                    int ver = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? 1 : 0;
                    linuxRc = xstat_linux(ver, filePath, buf);
                }

                if (linuxRc != 0)
                    return 0;

                return RuntimeInformation.ProcessArchitecture switch
                {
                    Architecture.X64 => (int)BitConverter.ToUInt64(buf, 16),
                    Architecture.Arm64 => (int)BitConverter.ToUInt32(buf, 20),
                    _ => 0,
                };
            }
            catch
            {
                return 0;
            }
        }

#pragma warning restore IDE1006

        #endregion
    }
}
