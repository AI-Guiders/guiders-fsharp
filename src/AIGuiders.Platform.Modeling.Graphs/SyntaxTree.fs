namespace AIGuiders.Platform.Modeling.Graphs

/// <summary>
/// Ordered, span- and trivia-preserving node for parametric AST/CST trees.
/// </summary>
type SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> =
    { Kind: 'Kind
      Span: 'Span
      LeadingTrivia: 'Trivia list
      Tokens: 'Token list
      Children: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> list
      TrailingTrivia: 'Trivia list }

/// <summary>Ordered parametric syntax tree rooted at <see cref="SyntaxNode{Kind, Token, Trivia, Span}"/>.</summary>
type Tree<'Kind, 'Token, 'Trivia, 'Span> =
    { Root: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> }

/// <summary>Pure functional constructors, folds, span queries, and graph projections over <see cref="Tree{Kind, Token, Trivia, Span}"/>.</summary>
[<RequireQualifiedAccess>]
module SyntaxTree =

    /// <summary>Create a leaf syntax node with no children and empty trivia.</summary>
    let leaf (kind: 'Kind) (span: 'Span) (tokens: 'Token list) : SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> =
        { Kind = kind
          Span = span
          LeadingTrivia = []
          Tokens = tokens
          Children = []
          TrailingTrivia = [] }

    /// <summary>Create an interior syntax node with ordered children and empty trivia.</summary>
    let node
        (kind: 'Kind)
        (span: 'Span)
        (tokens: 'Token list)
        (children: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> list)
        : SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> =
        { Kind = kind
          Span = span
          LeadingTrivia = []
          Tokens = tokens
          Children = children
          TrailingTrivia = [] }

    /// <summary>Attach leading and trailing trivia to a syntax node.</summary>
    let withTrivia
        (leading: 'Trivia list)
        (trailing: 'Trivia list)
        (syntaxNode: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>)
        : SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> =
        { syntaxNode with
            LeadingTrivia = leading
            TrailingTrivia = trailing }

    /// <summary>Wrap a root node in a <see cref="Tree{Kind, Token, Trivia, Span}"/>.</summary>
    let ofRoot (root: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>) : Tree<'Kind, 'Token, 'Trivia, 'Span> =
        { Root = root }

    /// <summary>Pre-order fold over all nodes in a subtree.</summary>
    let rec foldNode
        (folder: 'State -> SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> -> 'State)
        (state: 'State)
        (syntaxNode: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>)
        : 'State =
        let s1 = folder state syntaxNode
        syntaxNode.Children |> List.fold (foldNode folder) s1

    /// <summary>Pre-order fold over all nodes in <paramref name="tree"/>.</summary>
    let fold
        (folder: 'State -> SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> -> 'State)
        (state: 'State)
        (tree: Tree<'Kind, 'Token, 'Trivia, 'Span>)
        : 'State =
        foldNode folder state tree.Root

    /// <summary>Bottom-up catamorphism over a syntax node and its ordered children.</summary>
    let rec cata
        (algebra: 'Kind -> 'Span -> 'Trivia list -> 'Token list -> 'Result list -> 'Trivia list -> 'Result)
        (syntaxNode: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>)
        : 'Result =
        let childResults = syntaxNode.Children |> List.map (cata algebra)
        algebra
            syntaxNode.Kind
            syntaxNode.Span
            syntaxNode.LeadingTrivia
            syntaxNode.Tokens
            childResults
            syntaxNode.TrailingTrivia

    /// <summary>Map node kinds across the entire tree while preserving structure, spans, tokens, and trivia.</summary>
    let rec mapNodeKind
        (mapper: 'Kind -> 'Kind2)
        (syntaxNode: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>)
        : SyntaxNode<'Kind2, 'Token, 'Trivia, 'Span> =
        { Kind = mapper syntaxNode.Kind
          Span = syntaxNode.Span
          LeadingTrivia = syntaxNode.LeadingTrivia
          Tokens = syntaxNode.Tokens
          Children = syntaxNode.Children |> List.map (mapNodeKind mapper)
          TrailingTrivia = syntaxNode.TrailingTrivia }

    /// <summary>Map node kinds across <paramref name="tree"/>.</summary>
    let mapKind
        (mapper: 'Kind -> 'Kind2)
        (tree: Tree<'Kind, 'Token, 'Trivia, 'Span>)
        : Tree<'Kind2, 'Token, 'Trivia, 'Span> =
        { Root = mapNodeKind mapper tree.Root }

    /// <summary>Map spans across the entire tree.</summary>
    let rec mapNodeSpan
        (mapper: 'Span -> 'Span2)
        (syntaxNode: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>)
        : SyntaxNode<'Kind, 'Token, 'Trivia, 'Span2> =
        { Kind = syntaxNode.Kind
          Span = mapper syntaxNode.Span
          LeadingTrivia = syntaxNode.LeadingTrivia
          Tokens = syntaxNode.Tokens
          Children = syntaxNode.Children |> List.map (mapNodeSpan mapper)
          TrailingTrivia = syntaxNode.TrailingTrivia }

    /// <summary>Map spans across <paramref name="tree"/>.</summary>
    let mapSpan
        (mapper: 'Span -> 'Span2)
        (tree: Tree<'Kind, 'Token, 'Trivia, 'Span>)
        : Tree<'Kind, 'Token, 'Trivia, 'Span2> =
        { Root = mapNodeSpan mapper tree.Root }

    /// <summary>Map tokens across the entire tree.</summary>
    let rec mapNodeTokens
        (mapper: 'Token -> 'Token2)
        (syntaxNode: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>)
        : SyntaxNode<'Kind, 'Token2, 'Trivia, 'Span> =
        { Kind = syntaxNode.Kind
          Span = syntaxNode.Span
          LeadingTrivia = syntaxNode.LeadingTrivia
          Tokens = syntaxNode.Tokens |> List.map mapper
          Children = syntaxNode.Children |> List.map (mapNodeTokens mapper)
          TrailingTrivia = syntaxNode.TrailingTrivia }

    /// <summary>Map tokens across <paramref name="tree"/>.</summary>
    let mapTokens
        (mapper: 'Token -> 'Token2)
        (tree: Tree<'Kind, 'Token, 'Trivia, 'Span>)
        : Tree<'Kind, 'Token2, 'Trivia, 'Span> =
        { Root = mapNodeTokens mapper tree.Root }

    /// <summary>Pre-order sequence of all nodes starting from <paramref name="syntaxNode"/>.</summary>
    let rec descendants (syntaxNode: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>) : SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> seq =
        seq {
            yield syntaxNode
            for child in syntaxNode.Children do
                yield! descendants child
        }

    /// <summary>Source-order sequence of all leaf nodes (nodes without children).</summary>
    let leaves (syntaxNode: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>) : SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> seq =
        descendants syntaxNode
        |> Seq.filter (fun n -> List.isEmpty n.Children)

    /// <summary>Pre-order sequence of all tokens attached to <paramref name="syntaxNode"/> and its descendants.</summary>
    let tokens (syntaxNode: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>) : 'Token seq =
        descendants syntaxNode
        |> Seq.collect (fun n -> n.Tokens)

    /// <summary>
    /// Find the deepest node whose span contains <paramref name="pos"/> according to <paramref name="contains"/>.
    /// </summary>
    let findDeepestAt
        (contains: 'Span -> 'Pos -> bool)
        (pos: 'Pos)
        (tree: Tree<'Kind, 'Token, 'Trivia, 'Span>)
        : SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> option =
        let rec walk (syntaxNode: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>) =
            if not (contains syntaxNode.Span pos) then
                None
            else
                syntaxNode.Children
                |> List.tryPick walk
                |> Option.orElse (Some syntaxNode)
        walk tree.Root

    /// <summary>Collect all nodes matching <paramref name="predicate"/> in pre-order.</summary>
    let findAll
        (predicate: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> -> bool)
        (tree: Tree<'Kind, 'Token, 'Trivia, 'Span>)
        : SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> list =
        descendants tree.Root
        |> Seq.filter predicate
        |> Seq.toList

    /// <summary>Find the ancestry path from root to the first pre-order node matching <paramref name="predicate"/>.</summary>
    let pathTo
        (predicate: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> -> bool)
        (tree: Tree<'Kind, 'Token, 'Trivia, 'Span>)
        : SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> list option =
        let rec walk acc (syntaxNode: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>) =
            let nextAcc = syntaxNode :: acc
            if predicate syntaxNode then
                Some(List.rev nextAcc)
            else
                syntaxNode.Children
                |> List.tryPick (walk nextAcc)
        walk [] tree.Root

    /// <summary>
    /// Project an ordered syntax tree into a directed <see cref="Graph{Id, Node, Edge}"/>
    /// where each edge <c>(parent, child)</c> carries the 0-based child index.
    /// <paramref name="nodeId"/> receives the reversed 0-based tree path (root = <c>[]</c>) and node.
    /// </summary>
    let toGraph
        (nodeId: int list -> SyntaxNode<'Kind, 'Token, 'Trivia, 'Span> -> 'Id)
        (tree: Tree<'Kind, 'Token, 'Trivia, 'Span>)
        : Graph<'Id, SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>, int>
        when 'Id : comparison =
        let rec collect
            (path: int list)
            (syntaxNode: SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>)
            (nodeAcc: ('Id * SyntaxNode<'Kind, 'Token, 'Trivia, 'Span>) list)
            (edgeAcc: EdgeBinding<'Id, int> list)
            =
            let curId = nodeId path syntaxNode
            let nodeAcc1 = (curId, syntaxNode) :: nodeAcc
            syntaxNode.Children
            |> List.indexed
            |> List.fold
                (fun (nAcc, eAcc) (idx, child) ->
                    let childPath = idx :: path
                    let childId = nodeId childPath child
                    let binding = { From = curId; To = childId; Edge = idx }
                    collect childPath child nAcc (binding :: eAcc))
                (nodeAcc1, edgeAcc)

        let revNodes, revBindings = collect [] tree.Root [] []
        let nodeMap = revNodes |> List.rev |> Map.ofList
        let bindingList = List.rev revBindings
        { Nodes = nodeMap
          Bindings = bindingList
          OutAdj = bindingList |> List.groupBy (fun b -> b.From) |> Map.ofList
          InAdj = bindingList |> List.groupBy (fun b -> b.To) |> Map.ofList }
