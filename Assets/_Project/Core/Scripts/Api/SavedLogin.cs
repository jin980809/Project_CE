using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace ProjectCE.Core.Api
{
    /// <summary>
    /// 자동 로그인용으로 이 PC에 저장해 둔 로그인 토큰. 비밀번호는 저장하지 않는다. 로그아웃하면 서버에서도 못 쓰게 되고 여기서도 지운다.
    ///
    /// 파일을 게임이 켜져 있는 동안 혼자 열어 둔다. 왜: 같은 PC에서 창을 두 개 켜고 멀티를 시험할 때 둘 다 같은 계정으로 들어가지 않게,
    /// 먼저 켠 창만 자동 로그인을 쓴다. 두 번째 창은 파일을 열지 못해 저장도 불러오기도 하지 않고 평소처럼 로그인한다.
    /// </summary>
    public static class SavedLogin
    {
        private const int MaxBytes = 4096;

        private static FileStream _file;

        /// <summary>저장해 둔 토큰. 없거나 다른 창이 쓰고 있으면 null.</summary>
        public static string Load()
        {
            if (!Open() || _file.Length == 0 || _file.Length > MaxBytes)
            {
                return null;
            }

            try
            {
                var bytes = new byte[_file.Length];
                _file.Position = 0;
                var read = _file.Read(bytes, 0, bytes.Length);
                var token = Encoding.UTF8.GetString(bytes, 0, read).Trim();
                return token.Length == 0 ? null : token;
            }
            catch (IOException e)
            {
                Debug.LogWarning("[SavedLogin] 저장해 둔 로그인을 읽지 못했습니다: " + e.Message);
                return null;
            }
        }

        public static void Save(string token) => Write(token ?? "");

        public static void Clear() => Write("");

        private static void Write(string text)
        {
            if (!Open())
            {
                return;
            }

            try
            {
                var bytes = Encoding.UTF8.GetBytes(text);
                _file.SetLength(0);
                _file.Write(bytes, 0, bytes.Length);
                _file.Flush(true);
            }
            catch (IOException e)
            {
                // 저장에 실패해도 이번 로그인은 그대로 쓸 수 있다. 다음에 직접 로그인하면 된다.
                Debug.LogWarning("[SavedLogin] 로그인을 저장하지 못했습니다: " + e.Message);
            }
        }

        private static bool Open()
        {
            if (_file != null)
            {
                return true;
            }

            try
            {
                Directory.CreateDirectory(Application.persistentDataPath);
                // 에디터·빌드·ParrelSync 클론은 저장 폴더가 같아서 게임이 놓인 폴더별로 파일을 나눈다.
                var name = "login-" + Hash128.Compute(Application.dataPath) + ".dat";
                _file = new FileStream(Path.Combine(Application.persistentDataPath, name), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                Debug.Log("[SavedLogin] 다른 게임 창이 쓰고 있어 이 창에서는 자동 로그인을 쓰지 않습니다.");
                return false;
            }
        }

        // 에디터에서 플레이를 멈추거나 게임을 끌 때 놓아준다. 도메인 리로드를 끈 설정에서도 다음 플레이가 새로 열게 한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnPlay()
        {
            Close();
            Application.quitting -= Close;
            Application.quitting += Close;
        }

        private static void Close()
        {
            _file?.Dispose();
            _file = null;
        }
    }
}
