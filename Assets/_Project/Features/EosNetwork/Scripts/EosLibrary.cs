using System;
using System.IO;
using System.Runtime.InteropServices;
using Epic.OnlineServices;
using UnityEngine;

namespace ProjectCE.Features.EosNetwork
{
    /// <summary>
    /// 에디터에서 EOS DLL을 직접 올리고 내린다.
    /// 에디터는 한 번 올린 네이티브 DLL을 Play가 끝나도 내리지 않아서, 그냥 두면 두 번째 Play부터 EOS를 다시 시작할 수 없다.
    /// 그래서 에디터에서는 SDK의 "동적 연결"(EOS_DYNAMIC_BINDINGS, SDK가 에디터에서 자동으로 켬)을 쓰고 Play마다 DLL을 올리고 내린다.
    /// 빌드에서는 Unity가 DLL을 알아서 올리므로 아무것도 하지 않는다.
    /// </summary>
    internal static class EosLibrary
    {
#if UNITY_EDITOR_WIN
        private const string DllPath = "Assets/Plugins/EOS/Bin/EOSSDK-Win64-Shipping.dll";

        private static IntPtr _handle;

        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string path);

        [DllImport("kernel32", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FreeLibrary(IntPtr handle);

        [DllImport("kernel32", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr GetProcAddress(IntPtr handle, string name);

        public static bool Load()
        {
            if (_handle != IntPtr.Zero)
            {
                return true;
            }

            _handle = LoadLibrary(Path.GetFullPath(DllPath));
            if (_handle == IntPtr.Zero)
            {
                Debug.LogError($"[EOS] {DllPath}를 불러오지 못했습니다 (오류 {Marshal.GetLastWin32Error()}).");
                return false;
            }

            Bindings.Hook(_handle, GetProcAddress);
            return true;
        }

        public static void Unload()
        {
            if (_handle == IntPtr.Zero)
            {
                return;
            }

            Bindings.Unhook();
            FreeLibrary(_handle);
            _handle = IntPtr.Zero;
        }
#else
        public static bool Load() => true;

        public static void Unload()
        {
        }
#endif
    }
}
