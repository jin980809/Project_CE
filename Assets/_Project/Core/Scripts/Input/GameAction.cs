namespace ProjectCE.Core
{
    /// <summary>
    /// 설정에서 키를 바꿀 수 있는 동작. 저장은 이름으로 하므로 이름을 바꾸면 저장된 키가 풀린다.
    /// 마우스 단추, 숫자키(퀵슬롯), Esc, Alt는 여러 곳이 같이 써서 바꿀 수 없다.
    /// </summary>
    public enum GameAction
    {
        Forward,
        Back,
        Left,
        Right,
        Run,
        Jump,
        Dive,
        Interact,
        Rest,
        Drop,
        Rotate,
        Flip,
        View,
        EmptyHand,
        Bag,
        Map,
    }
}
