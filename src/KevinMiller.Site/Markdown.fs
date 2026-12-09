namespace KevinMiller.Site

open System.Text.RegularExpressions
open Markdig

module MarkdownRenderer =
    let private pipeline = MarkdownPipelineBuilder().UseAdvancedExtensions().Build()

    let private h1Pattern = Regex("""<h1\b""", RegexOptions.IgnoreCase ||| RegexOptions.Compiled)

    let private headingTagPattern =
        Regex("""<(?<close>/?)h(?<level>[1-6])\b""", RegexOptions.IgnoreCase ||| RegexOptions.Compiled)

    let private preOpenPattern =
        Regex("""<pre\b[^>]*>""", RegexOptions.IgnoreCase ||| RegexOptions.Compiled)

    let private imagePattern =
        Regex("""<img\b(?![^>]*\bloading=)""", RegexOptions.IgnoreCase ||| RegexOptions.Compiled)

    /// The page shell owns the single level-one heading. A body that uses h1
    /// (Markdown "#" or historical raw HTML) is shifted one level down so the
    /// document keeps one h1 and its relative outline.
    let demoteHeadings (html: string) =
        if h1Pattern.IsMatch(html) then
            headingTagPattern.Replace(
                html,
                MatchEvaluator(fun matched ->
                    let level = min 6 (int matched.Groups["level"].Value + 1)
                    let close = matched.Groups["close"].Value
                    $"<{close}h{level}")
            )
        else
            html

    /// Code keeps its line structure, so a long line scrolls inside Forma's
    /// code region (`.forma-code`: contained overflow) that is labeled and
    /// keyboard-focusable instead of widening the page (ULI-L05).
    let containCodeBlocks (html: string) =
        preOpenPattern.Replace(html, """<pre class="forma-code" role="region" aria-label="Code sample" tabindex="0">""")

    /// Article images are below the fold far more often than not; the browser
    /// may defer them. An explicit loading attribute in the source wins.
    let deferImages (html: string) =
        imagePattern.Replace(html, "<img loading=\"lazy\" decoding=\"async\"")

    let render (markdown: string) =
        Markdown.ToHtml(markdown, pipeline) |> demoteHeadings |> containCodeBlocks |> deferImages

    /// The article's words without markup, for excerpts, reading time and the
    /// search index.
    let plainText (markdown: string) =
        let text = Markdown.ToPlainText(markdown, pipeline)
        Regex.Replace(Regex.Replace(text, "<[^>]+>", " "), @"\s+", " ").Trim()
