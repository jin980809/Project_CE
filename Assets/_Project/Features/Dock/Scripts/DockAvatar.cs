using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.Inventory;
using UnityEngine;

namespace ProjectCE.Features.Dock
{
    /// <summary>
    /// 선착장 캐릭터 한 명의 겉모습: 섬과 같은 생존자 모델·동작에 대기실에서 고른 옷을 입힌다. 나(DockWalker)와 남(DockRemote)이 같이 쓴다.
    /// </summary>
    public sealed class DockAvatar : MonoBehaviour, ITravelWear
    {
        private const byte AirborneBit = 0x80;

        private GameObject _model;
        private GameObject _shoes;
        private CharacterLook _look;
        private HeldItemView _hands;

        /// <summary>몸 동작. 모델을 만들지 못했으면 null.</summary>
        public SurvivorMotion Motion { get; private set; }

        /// <summary>입고 있는 옷. 모자·셔츠·바지는 모델의 옷(SurvivorOutfit)이 이 값을 보고 켜고 끈다.</summary>
        public TravelWear WornTravelGear { get; private set; }

        public static DockAvatar Create(GameObject owner, CharacterLook look)
        {
            var avatar = owner.AddComponent<DockAvatar>();
            avatar._model = SurvivorBody.Create(owner.transform);
            if (avatar._model != null)
            {
                avatar.Motion = new SurvivorMotion(avatar._model);
                avatar._shoes = CharacterModels.WearShoes(avatar._model);
            }

            avatar.Dress(look);
            return avatar;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register() => DockLobby.Warm = Warm;

        // 한 명을 만들었다 바로 지운다. 읽은 파일은 메모리에 남아서, 선착장에 들어갈 때 멈칫하지 않는다.
        private static void Warm()
        {
            var spare = new GameObject("DockWarm");
            try
            {
                Create(spare, default);
            }
            finally
            {
                Destroy(spare);
            }
        }

        public void Wear(CharacterLook look)
        {
            if (!look.Equals(_look)) Dress(look);
        }

        private void Dress(CharacterLook look)
        {
            _look = look;
            WornTravelGear = look.Worn;
            if (_shoes != null) _shoes.SetActive(look.Worn.Has(TravelWear.Shoes));
            CharacterDresser.Dress(_model, look);
        }

        /// <summary>사다리를 손에 들려 보인다. 동작(Motion.Tick) 다음에 매 프레임 불러야 손을 따라간다.</summary>
        public void Hold(bool ladder)
        {
            if (_hands == null)
            {
                if (!ladder) return;
                _hands = gameObject.AddComponent<HeldItemView>();
            }

            // 섬에서 다른 사람 손을 그리는 방식을 내 캐릭터에도 쓴다. 섬의 내 손은 가방(PlayerInventory)이 있어야 그려진다.
            _hands.SetRemote(ladder ? ResourceType.LadderKit : (ResourceType?)null, 0);
            _hands.Refresh();
        }

        private void OnDestroy() => Motion?.Dispose();

        // ---- 다른 PC로 보내는 동작 ----

        public static byte Pack(SurvivorMotion.Activity activity, bool airborne) => (byte)((byte)activity | (airborne ? AirborneBit : 0));

        /// <summary>받은 동작. 선착장에서 하지 않는 동작 번호면 그냥 서 있는 것으로 본다.</summary>
        public static SurvivorMotion.Activity Unpack(byte packed, out bool airborne)
        {
            airborne = (packed & AirborneBit) != 0;
            var activity = (SurvivorMotion.Activity)(packed & ~AirborneBit);
            switch (activity)
            {
                case SurvivorMotion.Activity.Swim:
                case SurvivorMotion.Activity.Climb:
                case SurvivorMotion.Activity.ClimbEnter:
                case SurvivorMotion.Activity.ClimbExit:
                case SurvivorMotion.Activity.SitBench:
                    return activity;
                default:
                    return SurvivorMotion.Activity.None;
            }
        }
    }
}
