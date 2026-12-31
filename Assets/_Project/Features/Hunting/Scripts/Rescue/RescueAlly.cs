using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>동료 구조(H-03)에서 보는 다른 참가자 한 명. 로컬 멀티가 매 프레임 채워 IslandField.SetAllies로 넘긴다.</summary>
    public struct RescueAlly
    {
        /// <summary>아바타 번호(netId).</summary>
        public uint Id;
        public string Name;
        /// <summary>아바타의 발 위치와 방향(업힌 사람이 따라갈 때 씀).</summary>
        public Transform Root;
        /// <summary>손이 닿는지 볼 자리. 쓰러져 있으면 누운 몸의 엉덩이 쪽.</summary>
        public Vector3 Position;
        public bool Down;
        /// <summary>피로에 지쳐 그 자리에서 잠들어 있는지(앞에서 E로 깨울 수 있음).</summary>
        public bool Dozing;
        /// <summary>쓰러진 채 부활 버튼을 눌렀는지.</summary>
        public bool ReviveAsked;
        /// <summary>이 사람을 업고 있는 사람(0이면 아무도 업지 않음).</summary>
        public uint Carrier;
        /// <summary>거점 안에 누워 있어 깨울 수 있는지(방장이 정함).</summary>
        public bool AtBase;
        /// <summary>켜진 횃불을 손에 들고 있는지(곁에 있으면 따뜻하다).</summary>
        public bool TorchHeld;
        /// <summary>깨우는(치료) 동작을 하고 있는지.</summary>
        public bool Tending;
        /// <summary>가까이 있으면 나를 밀어내는지. 쓰러짐·업힘·누움·사다리·뗏목 위에서는 밀지 않는다.</summary>
        public bool Pushes;
    }
}
