namespace ProjectCE.Core
{
    /// <summary>E 대상의 종류. 정면 각이 비슷하면 앞에 적힌 것이 먼저다(12-17 기획 C15). 순서를 바꾸면 우선순위가 바뀐다.</summary>
    public enum InteractKind
    {
        FuelCan,
        /// <summary>집을 것: 채집물, 바닥 재료, 쓰러진 짐승, 게·상어, 박힌 창과 화살.</summary>
        Pickup,
        /// <summary>시설: 작업대, 보관 상자, 모닥불·증류기, 문, 텐트, 사다리, 뗏목, 기장.</summary>
        Facility,
        Bush,
        Water,
    }
}
