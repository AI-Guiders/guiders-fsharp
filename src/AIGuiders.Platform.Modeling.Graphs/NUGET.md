# AIGuiders.Platform.Modeling.Graphs

Pure, zero-IO parametric Graph and ordered Syntax-Tree kernel for F# — indexed adjacency, BFS/Dijkstra/Tarjan SCC/Kahn toposort, composable reversible GraphPatch, sort-law validation, and Mermaid/DOT/DTO projections.

## What you get

- Indexed parametric graph (`Graph<'Id, 'Node, 'Edge>`):
  - `EdgeBinding<'Id, 'Edge>` — resolved `From` / `To` endpoints paired with typed domain edges
  - `Graph` module — `empty`, `create`, `ofBindings`, `createDeduplicated`, `merge` / `mergeWith`, `induce`, `filterNodes`, `filterEdges`, `reverse`, `mapNodes`, `mapEdges`, `outBindings` / `inBindings`
- Pure functional traversals (`GraphTraversal`):
  - `TraversalDirection` (`Forward` | `Backward` | `Undirected`)
  - `bfsLayers`, `reachableWithin`, `reachable`, `sliceNeighborhood`, `sliceDirected`
  - `shortestPath` (BFS unweighted) and `shortestWeightedPath` (Dijkstra over non-negative edge weights)
  - `stronglyConnectedComponents` (Tarjan SCC in condensation order), `findCycles`, `hasCycle`, `topologicalSort` (Kahn)
- Composable, reversible diffs (`GraphPatch`):
  - `GraphOp<'Id, 'Node, 'Edge>` (`UpsertNode` | `RemoveNode` | `AddEdge` | `RemoveEdge`)
  - `empty`, `ofOps`, `compose`, `apply`, `invertAgainst`, `diff`, `equivalent`
- Declarative validation (`GraphValidation`):
  - `SortRule<'EdgeKind, 'NodeSort>`, `compileSortRules`, `requireClosedEndpoints`, `validateEdgeSorts`, `validateEdgeSortsWith`, `forbidCycles`, `validateNodes`, `validateAll`
- Pure, zero-IO projections (`GraphProjection`):
  - `toMermaid` (with `MermaidLayout.Default | Elk` and per-edge `EdgeStyle` / `linkStyle`), `toSvg` (standalone layered SVG via `GraphLayout.packGrid`), `toDot`, `toDocument` (`GraphDocument<'NodeDto, 'EdgeDto>`), `sanitizeId`
- Layered DAG layout (`GraphLayout`):
  - `weakComponents`, `longestDagLayers`, `orderLayersBarycenter`, `layoutComponents`, `packGrid`
- Ordered syntax/CST tree (`SyntaxTree`):
  - `SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>` and `Tree<'Kind, 'Token, 'Trivia, 'Span>`
  - `leaf`, `node`, `withTrivia`, `fold`, `cata`, `mapKind`, `mapTokens`, `mapSpan`, `descendants`, `leaves`, `tokens`, `findDeepestAt`, `findAll`, `pathTo`, `toGraph`

## Quick start

```fsharp
open AIGuiders.Platform.Modeling.Graphs

type ServiceNode = { Id: string; Layer: string }
type DepEdge = { From: string; To: string; Kind: string }

let graph =
    Graph.create
        (fun n -> n.Id)
        (fun e -> e.From, e.To)
        [ { Id = "api"; Layer = "Web" }
          { Id = "core"; Layer = "Domain" } ]
        [ { From = "api"; To = "core"; Kind = "uses" } ]

let reachable = GraphTraversal.reachable TraversalDirection.Forward [ "api" ] graph
let topo = GraphTraversal.topologicalSort graph
let mermaid = GraphProjection.toMermaid (GraphProjection.defaultMermaidOptions (fun _ n -> n.Id)) graph
```

## Problem

- Strongly typed domain graphs (session graphs, wiring/dataflow graphs, architecture scenes) repeatedly re-implement k-hop neighborhood slicing, BFS/DFS reachability, cycle detection, topological sorting, and Mermaid/DOT rendering.
- Erasing domain node/edge discriminated unions into untyped string/object property bags sacrifices F# compile-time exhaustiveness checks.
- Mixing filesystem/JSON IO or mutable state into graph kernels breaks deterministic testing and reuse.

## Solution

- One pure, zero-IO parametric kernel (`Graph<'Id, 'Node, 'Edge>` + `Tree<'Kind, 'Token, 'Trivia, 'Span>`) that lets every domain model keep its own strongly typed node and edge types via lightweight key/endpoint projections.
- Immutable functional algorithms with FsCheck-verified algebraic laws (idempotent merge, k-hop slice containment, SCC/toposort soundness, associative patch composition, and exact diff inversion).
- Designed for the Guiders modeling kernel per `docs/adr/modeling/graphs/parametric-graph-kernel.md`.

## When not to use

- Huge mutable in-memory graphs requiring million-edge pointer mutation or GPU/BLAS linear algebra — this kernel prioritizes persistent structural equality and algebraic clarity over raw mutable throughput.
- File/JSON/network IO — use `GraphProjection.toDocument` and serialize in a host adapter layer.

## Learn more

- [Parametric Graph and Syntax-Tree Kernel ADR](https://github.com/AI-Guiders/guiders-fsharp/blob/develop/docs/adr/modeling/graphs/parametric-graph-kernel.md)
- [Guiders F# Modeling repository](https://github.com/AI-Guiders/guiders-fsharp)

---

MIT · [Source & issues](https://github.com/AI-Guiders/guiders-fsharp) · part of the Guiders federation
