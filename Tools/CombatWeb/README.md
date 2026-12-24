# Combat page

The game's new combat in a browser, without Unity. Needs the .NET SDK. Start it with `Start.cmd`, then open http://127.0.0.1:5187/ (it only answers this computer).

It is not a copy of the combat: it compiles the engine files of the game and reads the game's data.

| To change | Edit | To see it |
|---|---|---|
| Rules, enemy decisions, what the screen says and offers | `Assets/Scripts/Combat/Board/*.cs` | Save. The tool rebuilds, the page starts a new fight at the next click |
| Numbers, actions, weapons, armor, terrain, fields, enemy behaviour, encounters, texts | `Data/` | Save, then press Restart |
| Fighters the game does not have (adventurers, plague dog), bigger groups | `party.json` | Save, then press Restart |
| Looks of the page only | `Web/index.html` | Reload the page |

The Unity canvas draws the same `BoardScreen` as this page. Neither contains rules.

**After changing the engine:** `dotnet run -c Release -- check 30` plays random fights for 30 seconds by pressing whatever the screen offers, and reports crashes, buttons that do nothing, missing texts and impossible states.

**When a new property is added to actions, weapons or armor,** it has to be read in two places: `BoardLibrary.cs` for the game and `GameData.cs` here.
