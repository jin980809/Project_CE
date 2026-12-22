using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    // 근거리 채팅의 네트워크 쪽. 그리기는 ChatBubbles와 ChatHud, 입력은 ChatInput이 한다.
    // 보낸 말 → 방장이 거리를 재서 가까운 사람에게만 전달(TargetRpc). 멀리 있는 사람 PC에는 내용이 아예 가지 않는다.
    // 쓰는 중이라는 것만 SyncVar로 알린다. 쓰고 있는 내용은 보내지 않는다.
    public sealed partial class NetworkSurvivor
    {
        [SyncVar] private bool _chatting;

        private readonly Queue<double> _heard = new Queue<double>();
        private ChatBubbles _bubbles;

        /// <summary>채팅을 쓰는 중인지(머리 위 "...").</summary>
        internal bool Chatting => _chatting;

        /// <summary>말풍선이 뜨는 머리 위 자리. 이름표와 같다.</summary>
        internal Vector3 ChatPoint => transform.position + Vector3.up * (_down ? .7f : NameHeight);

        internal Font ChatFont => _font;

        internal ChatBubbles Bubbles => _bubbles;

        /// <summary>이름표와 말풍선에 적는 이름.</summary>
        internal string ShownName => _down ? _nickname + " (기절)" : _nickname;

        private void StartChat()
        {
            _bubbles = gameObject.AddComponent<ChatBubbles>();
            _bubbles.Init(this);
            if (!isLocalPlayer) return;
            gameObject.AddComponent<ChatHud>();
            gameObject.AddComponent<ChatInput>().Init(this, _bubbles);
        }

        internal void SetChatting(bool on)
        {
            if (isLocalPlayer && NetworkClient.ready) CmdSetChatting(on);
        }

        /// <summary>내 말을 보낸다. 내 화면에는 방장의 답을 기다리지 않고 바로 띄운다.</summary>
        internal void Say(string text)
        {
            if (!isLocalPlayer || !NetworkClient.ready) return;
            _bubbles.Add(text);
            CmdSay(text);
        }

        [Command]
        private void CmdSetChatting(bool on) => _chatting = on;

        [Command]
        private void CmdSay(string text)
        {
            text = ChatRules.Clean(text);
            if (text.Length == 0 || !ChatRules.TryPass(_heard, Time.unscaledTimeAsDouble, ChatRules.HostBurst)) return;
            foreach (var listener in All)
            {
                if (listener == null || listener == this || listener.connectionToClient == null) continue;
                if ((listener.transform.position - transform.position).sqrMagnitude > ChatRules.Range * ChatRules.Range) continue;
                TargetHear(listener.connectionToClient, text);
            }
        }

        [TargetRpc]
        private void TargetHear(NetworkConnectionToClient target, string text)
        {
            if (_bubbles != null) _bubbles.Add(text);
        }
    }
}
