namespace ProjectCE.Core
{
    /// <summary>인벤토리 창의 한 줄: 이름과 개수(또는 "3/4" 같은 표시값).</summary>
    public readonly struct InventoryLine
    {
        public readonly string Name;
        public readonly string Value;

        public InventoryLine(string name, string value)
        {
            Name = name;
            Value = value;
        }

        public InventoryLine(string name, int count) : this(name, count.ToString()) { }
    }
}
