using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 새가 앉을 수 있는 나뭇가지 자리 목록. 섬 생성(WorldGen)이 심은 나무에서 모으고, 사냥(Hunting)이 새를 앉힙니다.
    /// 두 기능이 서로를 직접 참조하지 않도록 Core에 둡니다.
    /// </summary>
    public interface IBirdPerches
    {
        /// <summary>섬을 다 만들기 전에는 null.</summary>
        IReadOnlyList<BirdPerch> BirdPerches { get; }
    }

    /// <summary>나뭇가지 위 새 자리 하나.</summary>
    public sealed class BirdPerch
    {
        private readonly Renderer _tree;

        public BirdPerch(Vector3 seat, Renderer tree)
        {
            Seat = seat;
            _tree = tree;
        }

        /// <summary>가지 윗면(월드 좌표). 새의 발이 닿는 곳.</summary>
        public Vector3 Seat { get; }

        /// <summary>나무가 그대로 서 있는지. 도끼로 찍히거나 베이면 원래 모양이 꺼지므로 그것으로 안다(다시 자라면 true).</summary>
        public bool Standing => _tree != null && _tree.enabled;
    }
}
