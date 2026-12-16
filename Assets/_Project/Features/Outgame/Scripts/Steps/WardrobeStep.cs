using System;
using System.Threading.Tasks;
using ProjectCE.Core;
using ProjectCE.Core.Api;
using UnityEngine;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 대기실에서 꾸미기 옷 고르기. 고르면 내 캐릭터에 바로 입히고, 방 사람들에게 알리고, 계정에 저장한다.
    /// 겉모습뿐이라 저장에 실패해도 방이나 준비 상태에는 영향을 주지 않는다.
    /// </summary>
    public sealed class WardrobeStep
    {
        private readonly OutgameFlow _flow;
        private bool _saving;
        private bool _dirty;

        /// <summary>지금 고른 차림.</summary>
        public CharacterLook Look { get; private set; }

        /// <summary>마지막 저장이 실패했는지. 다시 고르면 다시 저장해 본다.</summary>
        public bool SaveFailed { get; private set; }

        internal WardrobeStep(OutgameFlow flow)
        {
            _flow = flow;
        }

        /// <summary>방에 들어갈 때: 계정에 저장해 둔 차림을 꺼낸다.</summary>
        internal void LoadFromAccount()
        {
            // 방금 고른 옷을 아직 저장하는 중이면 계정 값이 옛것이다.
            if (_saving)
            {
                return;
            }

            SaveFailed = false;
            Look = CharacterLook.FromJson(_flow.Me?.Appearance);
        }

        public void Choose(CosmeticPart part, string id)
        {
            var next = Look.With(part, id);
            if (next.Equals(Look) && !SaveFailed)
            {
                return;
            }

            Look = next;
            _flow.Network.SetLook(next);
            _ = SaveAsync();
            _flow.NotifyChanged();
        }

        // 빠르게 여러 번 눌러도 요청은 한 번에 하나만 보내고, 끝났을 때 그 사이 바뀐 마지막 차림을 한 번 더 보낸다.
        // 순서가 뒤집혀 옛 차림이 나중에 저장되는 일도 막는다.
        private async Task SaveAsync()
        {
            _dirty = true;
            if (_saving)
            {
                return;
            }

            _saving = true;
            var account = _flow.Me?.AccountId;
            try
            {
                while (_dirty && _flow.Api.IsLoggedIn && _flow.Me?.AccountId == account)
                {
                    _dirty = false;
                    await _flow.Api.SetAppearanceAsync(Look.ToJson());
                    SaveFailed = false;
                }
            }
            catch (Exception e)
            {
                SaveFailed = true;
                Debug.LogWarning($"[Outgame] 고른 옷을 계정에 저장하지 못했습니다: {e.Message}");
            }
            finally
            {
                _dirty = false;
                _saving = false;
            }

            _flow.NotifyChanged();
        }
    }
}
