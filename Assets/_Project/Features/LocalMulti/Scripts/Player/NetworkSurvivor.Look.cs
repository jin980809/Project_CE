using System.Collections;
using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.Inventory;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 입고 있는 색 옷(CosmeticItems)의 색·무늬를 캐릭터에 보인다(12-16).
    /// 방장이 그 사람의 장비 사본에서 겉모습을 구해 SyncVar로 모두에게 퍼뜨린다. 그래서 서로 바꿔 입으면 색도 옮겨 간다.
    /// 옷을 입었는지·벗었는지는 그대로 TravelWear가 정한다. 여기서는 색·무늬만 바꾼다.
    /// </summary>
    public sealed partial class NetworkSurvivor
    {
        // 모델과 신발은 저마다 다른 때 생기고 알림도 없어서, 가끔 들여다보고 새로 생긴 것이 있을 때만 입힌다.
        private const float LookInterval = .1f;

        // CharacterLook.Pack
        [SyncVar] private string _look = "";

        private readonly List<Renderer> _lookRenderers = new List<Renderer>();
        private PlayerEquipment _lookEquipment;
        private Transform _dressedModel;
        private int _dressedCount;
        private CharacterLook _dressedLook;
        private GameObject _remoteShoes;
        private bool _remoteShoesTried;

        private IEnumerator Start()
        {
            var wait = new WaitForSecondsRealtime(LookInterval);
            while (true)
            {
                if (isServer) RefreshLook();
                if (isLocalPlayer) DressLocal();
                else if (isClient)
                {
                    ShowRemoteShoes();
                    if (_pack != null) _pack.SetRollColor(NameColor);
                    DressModel(_travelOutfit, CharacterLook.Unpack(_look));
                }
                yield return wait;
            }
        }

        [Server]
        private void RefreshLook()
        {
            if (connectionToClient != null && HostAuthority.HostPlayers.TryGet(connectionToClient.connectionId, out var player))
                _look = CosmeticItems.LookOf(player.Worn).Pack();
        }

        // 내 화면은 방장을 거치지 않고 내 장비 칸을 바로 본다.
        private void DressLocal()
        {
            var survivor = LocalIslandBootstrap.LocalSurvivor;
            if (survivor == null) return;
            if (_pack == null) _pack = SurvivorPack.Of(survivor);
            if (_pack != null) _pack.SetRollColor(NameColor);
            if (_lookEquipment == null) _lookEquipment = survivor.GetComponentInChildren<PlayerEquipment>();
            if (_lookEquipment != null)
                DressModel(survivor.GetComponentInChildren<SurvivorOutfit>(true), CosmeticItems.LookOf(_lookEquipment.CaptureWorn()));
        }

        private void DressModel(SurvivorOutfit outfit, CharacterLook look)
        {
            if (outfit == null) return;
            var model = outfit.transform.parent;
            model.GetComponentsInChildren(true, _lookRenderers);
            if (model == _dressedModel && _lookRenderers.Count == _dressedCount && look.Equals(_dressedLook)) return;
            _dressedModel = model;
            _dressedCount = _lookRenderers.Count;
            _dressedLook = look;
            CharacterDresser.Dress(model.gameObject, look);
        }

        // 내 생존자의 신발은 PlayerEquipment가 신기지만 남의 아바타에는 그것이 없어 맨발이었다.
        private void ShowRemoteShoes()
        {
            if (_travelOutfit == null) return;
            bool worn = new TravelWear(_travelWear).Has(TravelWear.Shoes);
            if (worn && _remoteShoes == null && !_remoteShoesTried)
            {
                // 모델이나 뼈가 맞지 않으면 만들지 못한다. 그때 계속 다시 만들지 않게 한 번만 해 본다.
                _remoteShoesTried = true;
                _remoteShoes = CharacterModels.WearShoes(_travelOutfit.transform.parent.gameObject);
            }
            if (_remoteShoes != null && _remoteShoes.activeSelf != worn) _remoteShoes.SetActive(worn);
        }
    }
}
