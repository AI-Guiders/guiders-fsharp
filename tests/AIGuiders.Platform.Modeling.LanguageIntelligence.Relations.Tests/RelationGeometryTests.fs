module AIGuiders.Platform.Modeling.LanguageIntelligence.Relations.Tests.RelationGeometryTests

open Xunit
open AIGuiders.Platform.Modeling.LanguageIntelligence.Relations

[<Fact>]
let ``TextSpan toLineRange and ofLineRange round-trip across LF and CRLF`` () =
    let text = "first\r\nsecond line\nthird"
    let span = TextSpan.create 2 8 2 12
    let range = TextSpan.toLineRange text span

    Assert.Equal("line", text.Substring(range.Start, LineRange.length range))
    Assert.Equal(span, TextSpan.ofLineRange text range)

[<Fact>]
let ``TextSpan forLineCorridor clamps lines and excludes trailing CR`` () =
    let text = "alpha\r\nbeta\r\ngamma"
    let span = TextSpan.forLineCorridor text 2 (Some 99)

    Assert.Equal(TextSpan.create 2 1 3 6, span)
    let range = TextSpan.toLineRange text span
    Assert.Equal("beta\r\ngamma", text.Substring(range.Start, LineRange.length range))

[<Fact>]
let ``TextSpan handles empty text cleanly`` () =
    let range = TextSpan.toLineRange "" (TextSpan.create 5 10 8 12)
    Assert.Equal(LineRange.create 0 0, range)
    Assert.Equal(TextSpan.create 1 1 1 1, TextSpan.ofLineRange "" range)

[<Fact>]
let ``TextNeedle tryFindUniqueLine finds unique line and rejects missing or ambiguous`` () =
    let text = "one\ntwo alpha\nthree alpha\nunique needle here\n"

    match TextNeedle.tryFindUniqueLine text "unique needle" with
    | Ok(span, range) ->
        Assert.Equal(TextSpan.create 4 1 4 19, span)
        Assert.Equal("unique needle here", text.Substring(range.Start, LineRange.length range))
    | Error e -> Assert.Fail $"unexpected error: {e}"

    Assert.Equal(Error "needle_not_found", TextNeedle.tryFindUniqueLine text "absent")
    Assert.Equal(Error "needle_ambiguous:2", TextNeedle.tryFindUniqueLine text "alpha")
    Assert.Equal(Error "need_T", TextNeedle.tryFindUniqueLine text "   ")
