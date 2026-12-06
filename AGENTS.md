# SpaceSnoop Agent & Contributor Guide

Guide for AI agents and human contributors adding features, UI text labels, or log messages to **SpaceSnoop**.

---

## Architecture & Localization Rules

All user-facing text must support **runtime switching** between English (`en`) and Russian (`ru`) via `LocalizationSource` / `CoreLoc` without restarting the application.

### 1. Where Resource Keys Live

Every key must exist in **both** language files with identical key names and compatible format placeholders (`{0}`, `{1}`, or named `{Property}` in log templates).

| Scope | English file | Russian file | Lookup API |
| --- | --- | --- | --- |
| `SpaceSnoop.Core` strings & core log templates | `SpaceSnoop.Core/Localization/CoreStrings_en.json` | `SpaceSnoop.Core/Localization/CoreStrings_ru.json` | `CoreLoc` (`SpaceSnoop.Core.Localization`) |
| `SpaceSnoop.Wpf` UI labels, tooltips, ViewModels, dialogs | `SpaceSnoop.Wpf/Localization/Strings_en.json` | `SpaceSnoop.Wpf/Localization/Strings_ru.json` | `LocalizationSource.Instance` / `{loc:Tr}` |
| `SpaceSnoop.Wpf` log messages & machine/MCP log lines | `SpaceSnoop.Wpf/Localization/LogStrings_en.json` | `SpaceSnoop.Wpf/Localization/LogStrings_ru.json` | `LogLocalization` + `AppLog` / `CoreLog` |

> **Resource lookup fallback:** `LocalizationSource.Get(key)` checks the WPF table first and falls back to `CoreLoc.Get(key)`. Still, place WPF UI keys in `Strings_*.json` and Core-only strings in `CoreStrings_*.json`.

---

## Adding New Text Labels

### 2. XAML Labels, Tooltips, Placeholders & Automation Names (`SpaceSnoop.Wpf`)

**Never hardcode Russian or English display literals directly in `.xaml` files.**

1. Add matching keys to both `SpaceSnoop.Wpf/Localization/Strings_en.json` and `SpaceSnoop.Wpf/Localization/Strings_ru.json` (prefix UI-only keys with `Ui.<Area>.<Name>`, or follow the area prefix already used in the target file).
2. Add the XAML namespace declaration in the view root:
   ```xml
   xmlns:loc="clr-namespace:SpaceSnoop.Wpf.Localization"
   ```
3. Bind static/single-key strings with `{loc:Tr ...}`:
   ```xml
   <TextBlock Text="{loc:Tr Ui.Logs.LevelLabel}" />
   <Button Content="{loc:Tr Ui.Diag.Reset}"
           ToolTip="{loc:Tr Ui.Diag.ResetTip}"
           AutomationProperties.Name="{loc:Tr Ui.Diag.Reset}" />
   ```
4. For formatted XAML strings (a template key combined with a bound value), use `LocFormatConverter`:
   ```xml
   <TextBlock>
       <TextBlock.Text>
           <MultiBinding Converter="{x:Static loc:LocFormatConverter.Instance}">
               <Binding Path="[Diag.Summary.Header]" Source="{x:Static loc:LocalizationSource.Instance}" />
               <Binding Path="AppName" />
               <Binding Path="AppVersion" />
           </MultiBinding>
       </TextBlock.Text>
   </TextBlock>
   ```
5. Avoid using `{loc:Tr}` directly inside `Style` `Setter.Value` when it needs dynamic `DataContext` switching; prefer a ViewModel computed property + `SubscribeWeak`, or bind directly on the element.

---

### 3. ViewModels & WPF C# Code (`SpaceSnoop.Wpf`)

- Read strings with `LocalizationSource.Instance.Get("Key")` or `LocalizationSource.Instance.Format("Key", args...)` (formats using `CoreLoc.CurrentCulture`).
- For dynamic plurals, store pipe-delimited forms (`"item|items"` in English, `"элемент|элемента|элементов"` for `1|2..4|other` in Russian) and call `LocalizationSource.Instance.PluralWord(count, key)` or `LocalizationSource.Instance.PluralFormat(count, key)`.
- Any ViewModel or custom element caching or exposing localized properties **must refresh on language switches** using weak subscription (never strong `+=` event handlers on the singleton):
  ```csharp
  LocalizationSource.Instance.SubscribeWeak(this, static vm => vm.OnLanguageChanged());
  ```
- For settings dropdown/selector enums, use `EnumOption<TEnum>.Localized(...)` in `SpaceSnoop.Wpf/ViewModels/Settings/SettingsOptions.cs`.

---

### 4. `SpaceSnoop.Core` Services & Formatters

- Use `CoreLoc.Get("Key")`, `CoreLoc.Format("Key", args...)`, `CoreLoc.PluralWord(count, "Key")`, and `CoreLoc.PluralFormat(count, "Key")`.
- Always pass `CoreLoc.CurrentCulture` when formatting numbers, sizes, or timestamps into user-facing text.

---

### 5. Log Messages (`CoreLog` & `AppLog`)

Do **not** write raw literal strings into `Log.*` or `_logger.Log*` calls. All application logs must support runtime switching both when written to `.log` files and when re-rendered inside `LogsPageView`.

1. Pick an unused numeric `EventId`:
   - `SpaceSnoop.Core/CoreLog.cs` (`1510+`) with template keys `"Log.<EventId>"` added to `CoreStrings_en.json` & `CoreStrings_ru.json`.
   - `SpaceSnoop.Wpf/Bootstrap/AppLog.cs` (`1000..2599+`) with template keys `"Log.<EventId>"` added to `LogStrings_en.json` & `LogStrings_ru.json`.
2. Add the typed helper method in `CoreLog` or `AppLog` calling `Write(logger, LogLevel.<Level>, <EventId>, nameof(<Method>), <exceptionOrNull>, args...)` and register `<EventId>` in that class's `EventIds` `FrozenSet<int>`.
3. Preserve **identical** Serilog placeholder names (`{Path}`, `{ElapsedMs:F1}`, `{Marker:l}`, etc.) in both EN and RU templates so `LocalizedLogEventRenderer` can re-render buffered `LogEvent` instances cleanly when the user toggles language.

---

### 6. Agent Prompts & MCP Tools

- **MCP `[Description(...)]` attributes** in `SpaceSnoop.Wpf/Mcp/*.cs` stay in **English** (schema metadata for AI clients).
- **MCP runtime errors, status strings, and toasts** returned to the user must use `LocalizationSource.Instance`; **MCP invocation/rejection logs** use `LogLocalization`.
- **Agent prompt additions** must be updated for both languages (`SpaceSnoop.Wpf/Agent/AgentPrompt.cs` and `AgentPrompt.English.cs`).

---

### 7. `KeepShell` NuGet Views & ViewModels

Do not modify external `KeepShell` package assemblies. When replacing or augmenting hardcoded Russian UI from `KeepShell` (e.g., `NavigationRailLocalization`, `DiagnosticsPageView` / `DiagnosticsPageViewModel`, `LogsPageView` / `LogsPageViewModel`, `LocalizedSplashLogger`), wrap the underlying KeepShell component/ViewModel inside `SpaceSnoop.Wpf` and map its `DataTemplate` in `SpaceSnoop.Wpf/Views/MainWindow.xaml`.

---

## Code & Architecture Constraints (Enforced by Tests)

- **500-line ceiling:** Every `.cs` file in `SpaceSnoop.Wpf/ViewModels/**` and `SpaceSnoop.Wpf/Mcp/**`, and every `.xaml` file in `SpaceSnoop.Wpf`, must stay at or below **500 lines** (`ArchitectureRuleTests`).
- **Platform gateway rule:** ViewModels in `SpaceSnoop.Wpf/ViewModels/**` must access OS/shell APIs only through `KeepShell.Services.Platform` abstractions (`ArchitectureRuleTests`).
- **WPF markup rules** (`XamlBindingRuleTests`):
  - All `pack://application:,,,` URIs must include `;component/` and the assembly name.
  - Read-only `ProgressBar.Value` bindings must specify `Mode=OneWay`.
- **JSON key parity:** All keys in `Strings_en.json` / `Strings_ru.json` and `CoreStrings_en.json` / `CoreStrings_ru.json` must match with non-empty values (`LocalizationTests`, `LocalizationWpfTests`).

---

## Verification Checklist

Run these checks before committing:

```powershell
# 1. Ensure zero Cyrillic literals remain in XAML files
rg -n "[А-Яа-яЁё]" SpaceSnoop.Wpf --glob "*.xaml"

# 2. Run localization, architecture, XAML binding, navigation, and smoke tests
dotnet test SpaceSnoop.Tests/SpaceSnoop.Tests.csproj --filter "FullyQualifiedName~LocalizationTests"
dotnet test SpaceSnoop.Wpf.Tests/SpaceSnoop.Wpf.Tests.csproj --filter "FullyQualifiedName~LocalizationWpfTests|FullyQualifiedName~ArchitectureRuleTests|FullyQualifiedName~XamlBindingRuleTests|FullyQualifiedName~BindingSmokeTests|FullyQualifiedName~DeferredNavigationTests"

# 3. Full solution tests & Release build
dotnet test SpaceSnoop.sln
dotnet build -c Release SpaceSnoop.sln --no-restore
```
