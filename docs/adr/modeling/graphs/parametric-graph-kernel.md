---
type: ADR
schema_version: 2
title: 'Parametric Graph and Syntax-Tree Kernel (AIGuiders.Platform.Modeling.Graphs)'
description: >-
  Extract domain-neutral parametric graph, ordered syntax-tree, traversal, patch, validation,
  and diagram-projection algorithms into AIGuiders.Platform.Modeling.Graphs so Ide.Session,
  lang-spec, dash-spec, and arch-spec specialize one kernel.
status: accepted
language: en-US
tags: [adr, modeling, graphs, ast, fsharp, architecture, refactoring]

dod:
  domain: modeling
  object: graphs
  decision: parametric-graph-kernel
aliases: []

boundaries:
  why: >-
    Graph representations and algorithms (k-hop sliceNeighborhood, forward/backward reachability,
    cycle/SCC detection, topological sort, deduplicating merge, graph patches, and Mermaid/DOT
    projection) plus span-preserving AST skeletons are duplicated across guiders-fsharp
    (Modeling.Ide.Session), lang-spec (WiringGraph/DataFlowGraph/SyntaxTree), dash-spec
    (WiringGraph/DataFlowGraph/SyntaxTree), and arch-spec (ArchitectureScene/render).
  when: >-
    Applies to all pure domain graphs and ordered syntax trees across F# Modeling packages and
    federation DSLs; excluded from runtime UI/IO adapters and legacy unmigrated DashSpec
    surfaces until explicitly adopted.
  where:
    include:
      - 'src/AIGuiders.Platform.Modeling.Graphs/**'
      - 'src/AIGuiders.Platform.Modeling.Ide.Session/**'
      - 'open/lang-spec/src/AIGuiders.Platform.Modeling.Language.Parse/**'
      - 'open/dash-spec/src/DashSpec.Modeling.Core/**'
      - 'open/arch-spec/src/**'
    exclude:
      - 'tests/**'

decision:
  what: >-
    Introduce AIGuiders.Platform.Modeling.Graphs in guiders-fsharp as a pure, zero-IO parametric
    kernel providing Graph<'Id, 'Node, 'Edge> (indexed out/in adjacency, deduplicating merge,
    forward/backward reachability, k-hop slice, shortest paths, Tarjan SCC/cycles, topological
    sort, GraphDiff/GraphPatch, declarative sort-law validator, and projection hooks for
    Mermaid/DOT/JSON) alongside a parametric Tree<'Kind, 'Token, 'Trivia, 'Span> base for
    ordered AST/CST trees. Domain models (SolutionGraph, CompileGraph, RelationGraph,
    WiringGraph, ArchitectureScene) keep their strongly typed node/edge DUs and supply
    lightweight key/endpoint projections and domain validation rules.
  trade_off: >-
    Requires thin projection/adapter boilerplate in each domain module and preserves separate
    domain wrapper types instead of erasing all domains into one dynamic property-bag graph,
    trading slight per-domain adapter code for compile-time F# DU exhaustiveness and zero
    runtime reflection.

alternatives:
  - id: untyped-property-bag-graph
    option: >-
      Store all domain graphs and ASTs in a single dynamic Node(kind, props) /
      Edge(kind, props) model.
    why: >-
      Loses compile-time type safety and F# discriminated union exhaustiveness checks in
      Ide.Session, WiringGraph, and AST passes, pushing schema bugs to runtime.
  - id: domain-local-copies
    option: >-
      Keep independent graph structures and BFS/DFS/patch helpers inside Ide.Session,
      lang-spec, dash-spec, and arch-spec.
    why: >-
      Continues duplicating identical algorithms (such as sliceNeighborhood in dash-spec and
      lang-spec and explicitDescendants in CompileGraph) and fixes bug/perf improvements four
      times.
  - id: third-party-graph-library
    option: >-
      Adopt an external mutable/OOP graph library (e.g. QuikGraph) directly in Modeling packages.
    why: >-
      Brings imperative mutable state, C#-centric APIs without structural equality/persistent
      patching, and extra third-party notice/compatibility surface inside pure F# Modeling.

invariants:
  - id: modeling.graphs.zero-io
    rule: >-
      AIGuiders.Platform.Modeling.Graphs contains zero filesystem, process, network, or
      serialization IO; all operations are pure and deterministic.
    enforcement: static-analysis
  - id: modeling.graphs.strong-domain-types
    rule: >-
      Domain packages retain their strongly typed node/edge discriminated unions and never erase
      domain semantics into untyped string/obj property bags at public Modeling boundaries.
    enforcement: manual
  - id: modeling.graphs.single-traversal-kernel
    rule: >-
      Reachability closures, k-hop neighborhood slicing, cycle/SCC detection, and topological
      sorting in Ide.Session, lang-spec, and arch-spec delegate to
      AIGuiders.Platform.Modeling.Graphs rather than duplicating BFS/DFS loops.
    enforcement: test
  - id: modeling.graphs.property-tested-laws
    rule: >-
      Core graph algebraic laws (merge idempotence, slice containment, SCC/toposort soundness,
      patch-apply invertibility/associativity) are verified with FsCheck property tests.
    enforcement: test

supersedes: []
superseded_by: []
depends_on: []
related:
  - target: GUIDERS-FSHARP-ADR-0002
    kind: complements
  - target: GUIDERS-FSHARP-ADR-0004
    kind: complements
  - target: GUIDERS-FSHARP-ADR-0010
    kind: constrains
  - target: GUIDERS-FSHARP-ADR-0012
    kind: extends

code_correspondence:
  anchors:
    - anchor:
        family: code
        file: src/AIGuiders.Platform.Modeling.Ide.Session/SolutionGraph.fs
        member: SolutionGraph
      role: subject
      invariants: [modeling.graphs.single-traversal-kernel, modeling.graphs.strong-domain-types]
    - anchor:
        family: code
        file: src/AIGuiders.Platform.Modeling.Ide.Session/CompileGraph.fs
        member: CompileGraph
      role: subject
      invariants: [modeling.graphs.single-traversal-kernel]
    - anchor:
        family: code
        file: src/AIGuiders.Platform.Modeling.Ide.Session/GraphPatch.fs
        member: GraphPatch
      role: subject
      invariants: [modeling.graphs.property-tested-laws]
    - anchor:
        family: code
        file: ../lang-spec/src/AIGuiders.Platform.Modeling.Language.Parse/Core/WiringGraph.fs
        member: WiringGraph
      role: subject
      invariants: [modeling.graphs.single-traversal-kernel, modeling.graphs.strong-domain-types]
    - anchor:
        family: code
        file: ../dash-spec/src/DashSpec.Modeling.Core/WiringGraph.fs
        member: WiringGraph
      role: subject
      invariants: [modeling.graphs.single-traversal-kernel]
---
