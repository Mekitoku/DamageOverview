# Damage Overview

Client plugin for Space Engineers 1, loaded by [Pulsar](https://github.com/SpaceGT/Pulsar).

It lists the damaged and destroyed blocks of your ship on the right side of the HUD. Without damage nothing is shown.

| Entry | Meaning |
|---|---|
| destroyed (red) | the block was shot or blown up and is gone |
| torn off (red) | the block broke off together with a part of the ship |
| broken (orange) | the block is still there, but too damaged to work |
| percent (yellow) | the block is damaged, but works |

- The ship is the grid of your cockpit with its rotors, pistons and hinges, without anything docked by connector.
- Armor is only counted, in the last line.
- Blocks that you have no access to, for example as a passenger on another player's ship, are listed with their type instead of their name.
- Blocks that you grind down or remove are not listed. Unfinished blocks are not damage.
- A destroyed block leaves the list as soon as the same block works again in the same place.
- Below the damage, or beside it, the plugin adds up the components that are missing for the repair. That includes all components of the lost blocks and leaves out what is already in a block. Each line shows available / needed: orange while something is missing, green when there is enough. Your own inventory and all inventories of the ship that you have access to count as available, docked ships do not.
- On foot the list stays visible up to 200 m from the ship. The last three ships are remembered.

## Keys

- **Scroll Lock**: list on / off
- **Shift + Scroll Lock**: forget the destroyed blocks

Key, length of the list and components (`ShowMaterials=false` hides them): `%AppData%\SpaceEngineers\DamageOverview.cfg`, created with the first start. Restart the game after a change.

## Limits

- Destroyed blocks are only known from the moment you first sat in the ship, and until you leave the world. On a server they are also forgotten when the ship gets out of sync range, because the game then removes it on your side.
- Blocks on a rotor, piston or hinge part that is gone completely stay in the list after a rebuild, because the new part is another grid. The same can happen after a merge. Clear the list with Shift + Scroll Lock.
- On a server the content of the ship's containers can be outdated, because the server only sends it while you have the terminal or a build menu open. Open the inventory in the terminal once to refresh it. Your own inventory is always up to date.

## How it works

No Harmony patches and no reflection on private members. The panel is an additional control of the HUD. Blocks that were ground down and blocks that were destroyed look the same on a client of a server, so the plugin checks which function of the game removed the block. After an error it turns itself off, the reason is in the game log, marked with `[DamageOverview]`.

## Build

```
dotnet build ClientPlugin -c Release
dotnet run --project Tests
```

The game folder is detected from Steam. To override it, add `-p:Bin64="<path>\Bin64"` to the first command.
Copy `ClientPlugin\bin\Release\net472\DamageOverview.dll` to `<Pulsar>\Legacy\Local\`.

## License

[MIT](LICENSE)
