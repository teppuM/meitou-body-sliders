> **Moved:** Body Sliders now lives in the shared [Kenshi Mods by Jame](https://github.com/teppuM/Kenshi-Mods-by-Jame/tree/main/body-sliders) repository. Please report new issues on the [shared issue tracker](https://github.com/teppuM/Kenshi-Mods-by-Jame/issues) and find future releases on the [shared releases page](https://github.com/teppuM/Kenshi-Mods-by-Jame/releases).

# Body Sliders

A code mod for [MeitouClient](https://meitou.kenshi.wiki) that adds body shape sliders to the character editor's Body tab, at character creation and at plastic surgeons. Nothing else is added to the interface. Shapes range from slimmer to much heavier on any humanoid character, and worn clothing and armor follow the shape.

Requires MeitouClient 0.36.0 or newer. The original Kenshi ignores this mod. It is still a prototype.

## Features
- **Fourteen body zones:** midsection (three zones), chest, shoulders, seat, waist and hips, thighs, calves, upper arms, forearms, neck, jaw and cheeks, hands and feet, each from -10 (slimmer) to +25 (heavier). The chest zone uses the breast bones on women and chest fullness on men.
- **Seven presets:** Vanilla, Slim, Stout, Portly, Corpulent, Pear and Burly.
- **Muscle overrides:** separate per-character controls for Muscle Definition (skill-driven skin muscle lines) and Muscle Bulk (Strength and smithing body widening). Choose From Skills (normal Kenshi behavior), Off, or Custom with a 0 to 100 slider to lock a fixed level regardless of skills, while leaving starvation untouched.
- **Live preview:** on MeitouClient versions with live editor body shapes, the preview reshapes as a slider moves. On older versions the shape appears once the character is in the world.
- **Multiplayer:** the shape travels with the character's look, so every player sees it.
- **Saves:** shapes save with the character. Animals and unedited characters are left alone.
- **Languages:** English, Russian, French, Spanish and Simplified Chinese, following the language the game is set to.

## Install
Subscribe on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3858878124), or download the zip from [Releases](https://github.com/teppuM/meitou-body-sliders/releases), unzip it into Kenshi's `mods` folder (it makes a `BodySliders` folder) and tick BodySliders in the Meitou Launcher. Do not run both copies at once.

## Building
Requires the .NET 11 SDK and an official MeitouClient release (0.36.0 or newer) to compile against.

```bash
dotnet build src/BodySliders.csproj -c Release -p:MeitouBin=/path/to/MeitouClient/
```

Put `BodySliders.dll`, `meitou.json`, the `locale` folders and the `BodySliders.mod` from a release in the mod folder.

## Problems
Report them on the [issues page](https://github.com/teppuM/meitou-body-sliders/issues) or the Workshop page.

## License
Public domain under the [Unlicense](LICENSE).
