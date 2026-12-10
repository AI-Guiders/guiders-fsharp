# Current State — `guiders-fsharp` (`AIGuiders.Platform.Modeling.*`)

**Назначение:** актуальная топология системы «как есть сейчас» — слои, ключевые точки входа, инварианты и их тестовые гейты.  
**Правило обновления:** менять этот файл в том же коммите, который меняет границы слоёв, список ключевых пакетов или инвариантные гейты. История и мотивация решений остаются в [`docs/adr/`](./adr/README.md).

---

## 1. Модель слоёв и границы зависимостей

| Слой | Роль | Примеры пакетов (`src/`) | Жёсткое правило |
|---|---|---|---|
| **Core / Identity / Paths** | Доменно-нейтральные примитивы, типизированные идентификаторы (`Identity<'entity, 'carrier>`, `NodeId`, `ProjectId`), `LogicalPath`, конверты интентов и билда | `Modeling.Core`, `Modeling.Paths`, `Modeling.Build`, `Modeling.Agent`, `Modeling.Routing`, `Modeling.Conformance`, `Modeling.Combinations`, `Modeling.Catalog`, `Modeling.Configurations` | Ноль прямого `File.*` / `Directory.*` IO |
| **Notations** | Чистые парсеры и алгебры нотаций (`[Kind:…]`, `/cmd`, `key=value`, аргументы, клавиатурные аккорды) | `Modeling.Notations.{Core,Bracket,Command,Argument,Keyboard}` | Без хостового IO и рантайма |
| **Language Kernel $\mathcal{L}(\Sigma)$** | Параметрическое микроядро компилятора (`Language.Parse`) и LRC-контракты (`Language`) | `Modeling.Language`, `Modeling.Language.Parse` | См. §2; без предметных существительных (`dashboard`, `card`, `heatmap`, …) |
| **Language & Session Adapters / Ports** | Адаптеры конкретных языков и входы графов для IDE/Workspace (порты остаются чистыми, физическое IO связывает Execution) | `Modeling.Language.Adapters.{Fcs,Gdl,Sql}`, `Modeling.Ide.Session.Ports.{DotNet,Workspace}` | Порты без прямой зависимости от ФС |
| **GDL Family** | Конкретный язык и парсеры GDL (`deck`, `catalog`, `config`, `ide-session`, `cockpit-logic`, команды и мелодии) | `Modeling.Gdl.{Core,Authoring,Expression,Presentation,Validation}`, `Modeling.Gdl.Command{,.Binding,.Melody}`, `Modeling.Gdl.Parse.{Deck,Catalog,Config,IdeSession,CockpitLogic}` | Живёт поверх нотаций и LRC |
| **IDE Session / Relations / Cockpit / Navigation** | Графы солюшена, отношений, навигации, соответствия док↔код, кокпита и CodeCenter | `Modeling.Ide.Session`, `Modeling.IdeSession.GateCatalog`, `Modeling.LanguageIntelligence.Relations`, `Modeling.Documentation.Correspondence`, `Modeling.Navigation{,.Policy}`, `Modeling.CodeCenter`, `Modeling.CommandPlane`, `Modeling.Cockpit.{Ids,Cds,Channels,Composition,DataBus,Rules}` | Ограничения графа и чистый Modeling |

---

## 2. Микроядро $\mathcal{L}(\Sigma)$: `AIGuiders.Platform.Modeling.Language.Parse`

Реализовано по [GUIDERS-FSHARP-ADR-0012](./adr/GUIDERS-FSHARP-ADR-0012-parametric-language-spine-from-dashspec.md):

```text
Text ──► Lexer (1 проход слева) ──► SurfaceAstNode / ParseTree / UnitEnvelope
                                           │
        ┌──────────────────────────────────┼──────────────────────────────────┐
        ▼                                  ▼                                  ▼
 UnitIndex.ofEnvelopes        UnitProjectorRegistry (плагины)        GrammarGraph / LanguageServerBridge
        │                                  │                                  │
        ▼                                  ▼                                  ▼
 ModuleImportResolver ──────► TypeCatalog + FlowGraph.typeCheck ──────► WiringGraph (LanguageObjectRef)
                                                                              │
                                                                              ▼
                                                            BlockFormatter / AstPrinter (выход в текст/HTML)
```

### Ключевые контракты и точки расширения
- **Параметризация языка ($\Sigma$) и самоописание на самом языке:** `Lexing/LanguageAlphabet.fs` + `Project/LanguageDefinition.fs` (`module language <name>` с блоками `extensions`, `literals`, `keywords`, `units`, `blocks`, `aliases`, `operators`, `subgrammars`, без F#-лямбд) + общий DRY-сахар `with ... end with` в `Construct.fs` — расширения файлов (`UnitFileExtensions`, `ProjectFileExtensions`), ключевые слова входа (`EntryKeywords`), модули/блоки, шаблоны алиасов (`HeaderRule`), триггеры однострочных заголовков (`BodylessBlockTriggers`), операторы и субграмматики (`SubgrammarRegistry`), манифест юнитов/импортов (`UnitManifest`), подключаемые литералы (`PrefixLiteralClassifier`, `IdentLiteralClassifier`).
- **Плагины проекции и валидации блоков:** `Document/UnitProjector.fs` (`UnitProjectorRegistry`) — ядро поставляет `UnitProjectorRegistry.core` (`registry`, `texts`, `types`, `flow` + валидатор `ports`); новые домены/субграмматики подключаются через `WithPlugin` / `WithBlockValidator` без изменения компилятора.
- **Типизированные ссылки и графы:**
  - `Syntax/LanguageObjectRef.fs` (`LanguageObjectKind` + `DotSyntax`, case-insensitive `CustomEquality`/`CustomComparison`),
  - `Core/WiringGraph.fs` и `Document/WiringGraphBuilder.fs` (`Nodes: IReadOnlyDictionary<LanguageObjectRef, WiringNode>`, `From/To: LanguageObjectRef`, `FromPort/ToPort: DotSyntax option`, `Scope: LanguageObjectRef option`),
  - `Core/DataFlowGraph.fs` и `DataFlow/FlowGraphProjector.fs` (`FlowGraph.typeCheck` → `DFLOW001..DFLOW004`).
- **Синтаксис и IDE-мост:** `Syntax/GrammarGraph.fs` (`expectedAt`, `diagnoseStatementTokens`, `GrammarConfig`), `LanguageServerBridge.fs` (диагностики, символы, автокомплит в контрактах `Modeling.Language`), `Formatting/BlockFormatter.fs` и `Syntax/AstPrinter.fs` (`synthesizeTypesUnit`, `mergeTypeIntoUnit`, `roundTripHolds`).
- **Встроенный нейтральный stdlib:** `stdlib/**/*.lang` (`rules`, `texts`, `operators`, `core_units`, `types/time.lang`) + `Core/CoreStdlib.fs` + `ILanguageWorkspaceSource` (`Core/LanguageWorkspaceSource.fs`).

---

## 3. Действующие архитектурные гейты (проверяемые тесты)

| Инвариант | Что проверяет | Где живёт гейт |
|---|---|---|
| **Нет прямого IO в Modeling** | Запрет `File.` / `Directory.` во всех `AIGuiders.Platform.Modeling.*` | `tests/AIGuiders.Platform.Modeling.Ide.Session.Tests/FederationPhase34ChecklistTests.fs` |
| **Текст только на входе и выходе** | Запрет `Regex`, `.Split`, `.Substring`, `.IndexOf`, `.LastIndexOf`, `.Replace` в `Language.Parse` вне `Lexing/`, `Formatting/`, `Syntax/AstPrinter.fs` | `tests/AIGuiders.Platform.Modeling.Language.Parse.Tests/TextBoundaryInvariantTests.fs` |
| **Чистота ядра $\mathcal{L}(\Sigma)$ и без глобального стейта** | Запрет доменных слов (`Dashboard`, `ApplyFilters`, `Chrome`, `dox-*`, …) и мутабельных глобальных синглтонов (`boundSource`, `embeddedUnits`, `.active`) в `Language.Parse` | `tests/AIGuiders.Platform.Modeling.Language.Parse.Tests/TextBoundaryInvariantTests.fs` |
| **Свойства компилятора и AST** | `FsCheck`-свойства по спанам, round-trip форматирования, изоляции $\Sigma$, эквивалентности форм `Construct`, `GrammarGraph` и `LanguageServerBridge` | `tests/AIGuiders.Platform.Modeling.Language.Parse.Tests/Wave{1,2,3}Properties.fs`, `Wave{2,3}Tests.fs` |

---

## 4. Активные треки / известные оговорки

- **Ветка `feat/lang-generalize`:** микроядро `Modeling.Language.Parse` доведено до паритета с `dash-spec @ d2836e95` по AST/графу, однопроходному конвейеру и инвариантам.
- **Следующий шаг (`guiders-platform`, `feat/archanalyze`):** подключить первую внешнюю субграмматику поверх `Modeling.Language.Parse` (описание архитектурных правил/границ → `WiringGraph` → `ArchitectureOracle` / `ArchUnitNET`).
- **Известный предсуществующий флейк вне `Language.Parse`:** в `Documentation.Correspondence.Tests` свойство `BRACKET totality` периодически ловит случайное `FsCheck`-зерно на управляющих символах при общем прогоне `slnx` (при изолированном перезапуске проходит `26/26`).
- **Экспериментальная ветка `feature/gdl-2.0` (`5c191b9`):** изолирована и не смешивается с `feat/lang-generalize`.
