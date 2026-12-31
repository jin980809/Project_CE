using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Farming
{
    /// <summary>한 사람이 하려는 일 하나. 혼자·방장은 바로 처리하고, 참가자는 방장에게 보낸다.</summary>
    public struct FarmRequest
    {
        public FarmOp Op;
        /// <summary>대상(밭·먹이통). 새로 놓거나 동물에게 하는 일이면 0.</summary>
        public long Id;
        /// <summary>쓰는 아이템(씨앗·물·먹이·잡은 동물·설치 세트).</summary>
        public ResourceType Item;
        public Vector3 Position;
        public float Yaw;

        /// <summary>Item 하나를 가방에서 쓰는 일인지.</summary>
        public bool Spends => Op is FarmOp.Plant or FarmOp.Water or FarmOp.PlaceTrough or FarmOp.Feed or FarmOp.Release;
    }
}
