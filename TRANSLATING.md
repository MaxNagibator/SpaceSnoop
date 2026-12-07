[Русский](TRANSLATING.ru.md)

# Translating SpaceSnoop

SpaceSnoop keeps its own text in two catalogs. Menus, dialogs and settings shared with other KeepShell applications are translated in [KeepShell.Localization](https://github.com/TheVSAKeeper/KeepShell.Localization). A full translation needs both.

## Files

1. `SpaceSnoop.Core/Localization/` holds text from the scan engine, sync, archiving, cleanup and Docker.
2. `SpaceSnoop.Wpf/Localization/` holds windows, pages, dialogs and chat.
3. `Strings.json` in each folder is the English reference. Create `Strings.<culture>.json` next to it with a culture tag such as `de` or `pt-BR`.
4. `Logs.<culture>.json` translates log messages shown on the log page. Keys are event IDs. Keep the named fields such as `{Path}` from the English template, which is in the `LoggerMessage` attribute with the same `EventId`.

A partial translation is fine. Missing strings fall back to English.

## Rules

1. Keep every key unchanged and translate only the values.
2. Keep format arguments such as `{0}` and `{1:N0}`. You can change their order. Write literal braces as `{{` and `}}`.
3. Translate counted words with the whole-number plural categories of your language from [Unicode CLDR](https://www.unicode.org/cldr/charts/48/supplemental/language_plural_rules.html). English uses `one` and `other`. Russian uses `one`, `few` and `many`. Give every category your language needs:

   ```json
   {
     "ScanNote.Drop.Object.plural.one": "{0:N0} object",
     "ScanNote.Drop.Object.plural.other": "{0:N0} objects"
   }
   ```

4. Leave product names, file names, command-line options and protocol text in English.

## Check

Build the solution. The build reports catalog problems as `KSL` warnings and errors, described in [build diagnostics](https://github.com/TheVSAKeeper/KeepShell.Localization/blob/master/docs/diagnostics.md).

```powershell
dotnet restore SpaceSnoop.sln --locked-mode
dotnet build SpaceSnoop.sln --no-restore
```

`KSL002` lists strings that are not translated yet. Fix every other diagnostic before sending a pull request.

## See the result

The settings page offers English, Russian and the Windows display language. To see a new language without changing Windows, render the screens with the gallery and the `--culture` option:

```powershell
dotnet run --project SpaceSnoop.Wpf/SpaceSnoop.Wpf.csproj -- --gallery C:\gallery-de --culture de
```

Check the images for cut-off text and wrong word forms. German and other long languages often need shorter labels.

## Send the translation

Open a pull request with the new catalogs. Mention which screens you checked in the gallery.
