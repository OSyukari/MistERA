using CombatBoard;

/// <summary>The board's texts from the game's dictionary, characters and items</summary>
public static class BoardText
{
    public static BoardWords For(BoardFight fight)
    {
        return new BoardWords
        {
            Query = key => LocalizeDictionary.QueryThenParse(key),
            ActorName = fight.GetName,
            WeaponName = w => w.Source is I_CombatItem item ? item.DisplayName : LocalizeDictionary.QueryThenParse(w.ID),
            ArmorName = a => a.Source is Item_Instance item ? item.DisplayName : LocalizeDictionary.QueryThenParse(a.ID)
        };
    }
}
