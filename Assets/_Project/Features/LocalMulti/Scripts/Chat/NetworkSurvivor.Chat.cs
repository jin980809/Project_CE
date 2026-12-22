using System.Collections.Generic;
using Mirror;
using ProjectCE.Features.Hunting;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    // 근거리 채팅의 네트워크 쪽. 그리기는 ChatBubbles와 ChatHud, 입력은 ChatInput이 한다.
    // 보낸 말 → 방장이 거리를 재서 가까운 사람에게만 전달(TargetRpc). 멀리 있는 사람 PC에는 내용이 아예 가지 않는다.
    // 쓰는 중이라는 것만 SyncVar로 알린다. 쓰고 있는 내용은 보내지 않는다.
    public sealed partial class NetworkSurvivor
    {
        [SyncVar] private bool _chatting;

        // 머리 뼈(목 위)에서 이름표까지의 높이, 이보다 덜 내려갔으면 선 것으로 보는 만큼(m), 높이가 따라가는 빠르기.
        private const float OverHead = .55f, StandSlack = .25f, HeadSharpness = 8f, DownHeight = .7f;

        private float _headHeight = NameHeight;
        private int _headFrame = -10;
        private bool _seated;
        private Transform _myHead;

        private readonly Queue<double> _heard = new Queue<double>();
        private ChatBubbles _bubbles;

        /// <summary>채팅을 쓰는 중인지(머리 위 "...").</summary>
        internal bool Chatting => _chatting;

        /// <summary>말풍선이 뜨는 머리 위 자리. 이름표와 같다.</summary>
        internal Vector3 ChatPoint => transform.position + Vector3.up * HeadHeight;

        /// <summary>발에서 이름표까지의 높이. 앉거나 누우면 머리를 따라 내려온다(12-22). 말풍선과 이름표가 같이 쓴다.</summary>
        private float HeadHeight
        {
            get
            {
                if (_down) return DownHeight;
                if (_headFrame == Time.frameCount) return _headHeight;
                // 한동안 그리지 않았으면 미끄러지지 않고 바로 맞춘다.
                bool jump = Time.frameCount - _headFrame > 5;
                _headFrame = Time.frameCount;
                float want = WantedHeadHeight();
                _headHeight = jump ? want : Mathf.Lerp(_headHeight, want, 1f - Mathf.Exp(-HeadSharpness * Time.deltaTime));
                return _headHeight;
            }
        }

        private float WantedHeadHeight()
        {
            float height = NameHeight;
            if (isLocalPlayer)
            {
                // 내 아바타에는 모델이 없으므로 내 생존자의 머리를 본다.
                var body = LocalIslandBootstrap.LocalSurvivor;
                if (_myHead == null && body != null) _myHead = SurvivorBody.Bone(body, "Head");
                if (_myHead != null && body != null) height = _myHead.position.y - body.position.y + OverHead;
            }
            else if (_headBone != null) height = _headBone.position.y - _model.position.y + _modelPosition.y + OverHead;
            height = Mathf.Clamp(height, DownHeight, NameHeight);
            // 걷거나 일할 때 머리가 흔들리는 것까지 따라가면 글자가 떨린다. 앉거나 누웠을 때만 따라가고,
            // 앉은 채 먹거나 마셔서 동작이 바뀌어도 일어날 때까지는 그대로 따라간다.
            bool low = height < NameHeight - StandSlack;
            var activity = (SurvivorMotion.Activity)_activity;
            _seated = low && (_seated || activity is SurvivorMotion.Activity.Sit or SurvivorMotion.Activity.RodSit or SurvivorMotion.Activity.Sleep)
                && activity != SurvivorMotion.Activity.Swim && !SurvivorMotion.OnLadder(activity);
            return _seated ? height : NameHeight;
        }

        internal Font ChatFont => _font;

        internal ChatBubbles Bubbles => _bubbles;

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
