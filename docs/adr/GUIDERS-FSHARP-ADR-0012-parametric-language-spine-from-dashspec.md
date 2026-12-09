# GUIDERS-FSHARP-ADR-0012: Параметрический языковой каркас $\mathcal{L}(\Sigma)$ на базе зрелого среза `DashSpec.Modeling.Parse`

| | |
|---|---|
| **Status** | Accepted & Implemented (волны 1–4 выполнены на ветке `feat/lang-generalize`) |
| **Date** | 2026-12-10 |
| **Tags** | #guiders #fsharp #language #grammar #dashspec #generalization #formal-language #ast #pbt |
| **Related** | [GUIDERS-FSHARP-ADR-0002](./GUIDERS-FSHARP-ADR-0002-model-guild-fsharp-ownership.md) · [GUIDERS-FSHARP-ADR-0009](./GUIDERS-FSHARP-ADR-0009-document-open-language-profile-routing.md) · [GUIDERS-FSHARP-ADR-0010](./GUIDERS-FSHARP-ADR-0010-property-based-testing-conformance.md) · `DashSpec.Modeling.Parse` (`d2836e95`) · `AIGuiders.Platform.Modeling.Language` |

---

## Context

Платформе требуется единый, зрелый языковой каркас для декларативных языков с блочной и потоковой семантикой (в первую очередь — для `GDL` и в перспективе для самого `DashSpec` и будущих DSL вроде архитектурного). При проектировании соблюдаются три ограничения:

1. **Не переписывать работающий движок с нуля.** В `AI-Guiders/dash-spec` (проверено на коммите `d2836e95` после предварительной нарезки переросших файлов в `Syntax/`) уже отлажен компиляторный конвейер (`DashSpec.Modeling.Parse` + базовые типы в `DashSpec.Modeling.Core`): лексинг с индуктивной алгеброй операторов (`OperatorAtom`, `Operator.Composite`), `BlockSyntax` (`{ … }` и `… end kind`), спаносохраняющий AST (`SurfaceSyntax`), `BlockFormatter`, `AstPrinter`, `Construct`, `UnitGrammar`, `BlockGrammar`, `FlowPorts` / `FlowLinks`, `UnitIndex`, `ModuleImportResolver`, `UnitProjector` и `GrammarGraph`.
2. **Не рефакторить и не ломать сам `DashSpec`.** `DashSpec` продолжает работать на своём контуре без каких-либо изменений; переезд `DashSpec` на общий слой — опциональный будущий шаг.
3. **Не смешивать с сырыми прототипами.** Экспериментальная кодогенерация `GdlLanguageWorkbench` остаётся изолированной на ветке `feature/gdl-2.0`; данный трек (`feat/lang-generalize`) опирается только на проверенный компиляторный конвейер из `DashSpec.Modeling.Parse` и `DashSpec.Modeling.Core`.

---

## Decision

### 1. Математическая модель: формальный язык $\mathcal{L}(\Sigma)$ как обобщение по алфавиту

Любой язык семейства (`DashSpec`, `GDL`, `Arch` и др.) определяется одной и той же грамматической машиной, параметризованной **алфавитом $\Sigma$ (`LanguageAlphabet`)** и правилами проекции:

$$\mathcal{L}(\Sigma) = \Sigma_{\text{keywords, modules, blocks, literals, schemas, ports, transitions}} \;\oplus\; \text{Shared Engine } (\text{Lexer} \to \text{SurfaceSyntax} \to \text{Unit/Block/Construct} \to \text{Wiring} \to \text{GrammarGraph})$$

- **Ядро** (`AIGuiders.Platform.Modeling.Language.Parse`) не знает конкретных предметных существительных (`dashboard`, `card`, `diagram`, `heatmap`, `guild`, `ldap`).
- **Конкретный язык** задаёт лишь свой `LanguageAlphabet` ($\Sigma$), схемы конструктов/свойств и плагины `UnitProjector` (`Declaration | Consumer | Root`).

### 2. Точный переносимый срез (cherry-pick по составу модулей, без рендера и предметки `DashSpec`)

Источник переноса: `AI-Guiders/dash-spec @ d2836e95`. В `src/AIGuiders.Platform.Modeling.Language.Parse/` переносятся **только** доменно-нейтральные файлы компиляторного конвейера:

| Слой | Источник в `dash-spec` | Что **НЕ** переносится |
|---|---|---|
| **Ядро типов / ошибок / графов** | `DashSpec.Modeling.Core/{ParseErrors,Diagnostics,SubgrammarRegistry,ImportKind,WiringGraph,TypeSystem,ValueTypes,DataFlowGraph}.fs` | `IanaZoneConverter`, `TimeShiftToIanaResolver`, `UtcOffsetZoneLiteral`, `FlowPlacementAnchors`, `BuiltinScalarTransforms`, `DashSpecRules` |
| **Лексинг и синтаксис** | `DashSpec.Modeling.Parse/Lexing/*`, `Syntax/*`, `BlockSyntax.fs`, `Formatting/*`, `Table/TableLiteral.fs`, `Alias/AliasBlockParser.fs` | — |
| **Конструкты и грамматики** | `Construct.fs`, `PropertySchemas.fs`, `AccessorGrammar.fs`, `MemberGrammar.fs`, `BlockGrammar.fs`, `UnitGrammar.fs`, `PropertyBlockParser.fs`, `ParserUtilities.fs`, `ParseOptions.fs` | — |
| **Потоки и модули** | `DataFlow/{FlowPortsParser,FlowLinkParser,FlowLinkBlockParser}.fs`, `Document/{UnitSource,UnitIndex,UnitImport,ModuleImportGuard,ModuleImportResolver,UnitProjector}.fs` | `Card/`, `Diagram/`, `Filter/`, `DataSource/`, `Layout/`, `Toolbar/`, `CompositeSql`, `ManagedViews`, `Dashboard*` |

### 3. Четыре точечные правки (точки обобщения $\Sigma$)

После переноса среза и выравнивания имён (`DashSpec.*` $\to$ `AIGuiders.Platform.Modeling.Language.*`) выполняются ровно четыре точечных обобщения:

1. **Алфавит ключевых слов и доменные литералы (`Lexing`):**
   - `DashSpecKeywords` заменяется передаваемым `LanguageAlphabet` (`ModuleKinds`, `BlockKinds`, `ControlKeywords`, `Subgrammars`, `ImportKinds`).
   - Доменные литералы (`RelativeDay`, `TimeShift`, `IanaZone` с `ianaRegionPrefixes`, `HexColor`) выносятся из жёсткого `TokenKind` в подключаемый `ILiteralClassifier` (или `DomainLiteral of kind: string * text: string`), оставляя в базовом `TokenKind` только универсальные токены.
2. **Опрос субграмматик в `SurfaceSyntax`:**
   - Остаточные частные проверки (`isCardsParent`, `isLayoutSubBlock`) заменяются единым опросом `SubgrammarRegistry` из активного $\Sigma$.
3. **Развязка `GrammarGraph` и `UnitProjector` от конкретных подсистем:**
   - Удаляются две боковые ссылки из ядра (`open DashSpec.Modeling.Parse.Diagram` в `GrammarGraph`, `open DashSpec.Modeling.Parse.Layout` в `UnitProjector`); соответствующие реестры (`DomainKindRegistry`, `ContainerRules`, `LineTransitions`) поставляются через конфигурацию языка $\Sigma$.
4. **Конфигурация проекта и мост к IDE (`UnitIndex` + `Modeling.Language`):**
   - `UnitIndex` и `ModuleImportResolver` отвязываются от `DashSpecProjectConfig` в пользу нейтрального `LanguageProjectConfig`.
   - Проекция диагностик, символов и `GrammarGraph.expectedAt` подключается к контрактам из `AIGuiders.Platform.Modeling.Language` (`Kernel.fs`).

### 4. Порядок реализации и критерий готовности (волны 1–3 + PBT по ADR-0010)

| Волна | Состав | Критерий проверки |
|---|---|---|
| **Волна 1** | `LanguageAlphabet` ($\Sigma$) + `Lexing` + `Syntax` + `Formatting` + `AstPrinter` + `SubgrammarRegistry` | Выполнено (`3a82d60`); `FsCheck` свойства по спанам, форматированию и изоляции $\Sigma$ |
| **Волна 2** | `TableLiteral` + `Construct` + `PropertySchemas` + `Accessor/Member/Block/UnitGrammar` + `FlowPorts` / `FlowLinks` + `TypeProjector` + `RuleManifest`/`RuleTexts` | Выполнено (`50c72bd`); эквивалентность форм `Construct`, проекция типов/потоков и самоописание в `.ds` фикстурах |
| **Волна 3** | `CoreStdlib` (`rules`, `texts`, `operators`, `types/time.lang`) + `ILanguageWorkspaceSource` порт + `LanguageProjectConfig` + `UnitSource/UnitIndex` + `ModuleImportGuard/Resolver` + `UnitProjector` + `LanguageCompiler` + `GrammarGraph` + `LanguageServerBridge` | Выполнено (`c98242f`, `3e33dfb`); расширения файлов (`.ds`/`.gdl`/`.lang`) и ключевые слова входа (`EntryKeywords`) вынесены в `LanguageAlphabet` |
| **Волна 4** | Полный паритет AST/графа (`LanguageObjectRef`, `TypeInvariantLaws`, `AstPrinter` type-synthesis/merge/roundTrip/HTML, `GrammarGraph.diagnoseStatementTokens`, `FlowGraphProjector` + `FlowGraph.typeCheck`, `WiringGraph` на `LanguageObjectRef`), однопроходный конвейер (`Lexer.tokenizeHeader` + `UnitIndex.ofEnvelopes`) и инвариантные гейты | Выполнено (`feat/lang-generalize`); `TextBoundaryInvariantTests` + `FederationPhase34ChecklistTests` зелёные; микроядро готово к внешним плагинам (вкл. субграмматики Living Spec) |

---

## Инварианты ядра

1. **Один лексинг слева, внутри — ноды и граф, текст на выходе (`TextBoundaryInvariantTests`):**
   - `LanguageCompiler` парсит каждый юнит ровно один раз (`parseOne`) и строит `UnitIndex.ofEnvelopes`, `ModuleImportResolver`, `FlowGraph`, `WiringGraph` и `BlockFormatter`/`AstPrinter` поверх `SurfaceAstNode` и типизированного `LanguageObjectRef` / `DotSyntax`.
   - За пределами `Lexing/` (включая `PipeTable`), `Formatting/` и `Syntax/AstPrinter.fs` запрещены `Regex`, `.Split`, `.Substring`, `.IndexOf`, `.LastIndexOf`, `.Replace`.
2. **Без прямого IO и глобального мутабельного стейта (`FederationPhase34ChecklistTests`, `TextBoundaryInvariantTests`):**
   - Вся работа с ФС идёт через явный `ILanguageWorkspaceSource`; `UnitGrammar` работает только с `ParseTree`/`SurfaceAstNode`; `LanguageCompiler` не зависит от конкретных парсеров блоков (валидация через `UnitProjectorRegistry`).
3. **Микроядро + плагины:**
   - Базовый движок расширяется через `LanguageAlphabet`, `UnitProjectorRegistry` (проекторы юнитов и валидаторы блоков) и `GrammarConfig`, не вшивая предметные сущности в ядро.

---

## Consequences

- `guiders-fsharp` получает боевой, доменно-независимый языковой компиляторный слой без ожидания доработки `feature/gdl-2.0` и без какого-либо вмешательства в `DashSpec`.
- Ветка `feat/archanalyze` (`guiders-platform`) сможет описать язык архитектурных правил как первый чистый алфавит $\Sigma$ поверх `AIGuiders.Platform.Modeling.Language.Parse`, сосредоточившись на исполнительной части (`ArchitectureOracle`, `ArchUnitNET`, CLI `RoslynProbe`, аудит лицензий).
- `DashSpec` в будущем сможет мигрировать на этот общий пакет по желанию, просто подставив свой `LanguageAlphabet` и плагины `UnitProjector`.
