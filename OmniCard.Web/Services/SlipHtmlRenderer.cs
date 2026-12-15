using System.Globalization;
using System.Net;
using System.Text;
using OmniCard.Shared.Sales;

namespace OmniCard.Web.Services;

/// <summary>
/// A <see cref="SlipDocument"/> as a print-ready roll page, the same way <see cref="ReceiptHtmlRenderer"/> prints a
/// receipt: the page is the roll's width and is measured to the content's height before the print dialog opens.
/// </summary>
public static class SlipHtmlRenderer
{
    public static string Render(SlipDocument doc, bool autoPrint = true)
    {
        var w = doc.WidthMm.ToString(CultureInfo.InvariantCulture);
        var m = doc.MarginMm.ToString(CultureInfo.InvariantCulture);
        var f = doc.FontPointSize.ToString(CultureInfo.InvariantCulture);

        var sb = new StringBuilder();
        sb.Append("<!doctype html><html><head><meta charset=\"utf-8\">");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        sb.Append($"<title>{Enc(doc.Title)}</title><style>");
        sb.Append($"@page{{size:{w}mm auto;margin:0;}}");
        sb.Append("*{box-sizing:border-box;}html,body{margin:0;padding:0;}");
        sb.Append($"#rcpt{{width:{w}mm;padding:{m}mm;font-family:'Segoe UI',Arial,sans-serif;font-size:{f}pt;color:#000;line-height:1.25;}}");
        sb.Append(".c{text-align:center;}.b{font-weight:700;}");
        sb.Append($".name{{font-size:calc({f}pt + 3pt);}}");
        sb.Append(".logo{display:block;margin:0 auto 4px;max-height:64px;max-width:100%;}");
        sb.Append("hr{border:none;border-top:1px solid #000;margin:4px 0;}");
        sb.Append("table{width:100%;border-collapse:collapse;}td{padding:1px 0;vertical-align:top;}");
        sb.Append("td.a{text-align:right;white-space:nowrap;padding-left:4px;}");
        sb.Append("@media screen{.bar{position:fixed;top:0;right:0;background:#f3f3f3;padding:8px;font-family:Arial;font-size:12pt;border:1px solid #ccc;}.bar button{font-size:12pt;padding:4px 12px;cursor:pointer;}}");
        sb.Append("@media print{.bar{display:none;}}");
        sb.Append("</style></head><body>");
        sb.Append("<div class=\"bar\"><button onclick=\"window.print()\">Print</button></div>");
        sb.Append("<div id=\"rcpt\">");

        if (!string.IsNullOrWhiteSpace(doc.CompanyLogoUrl))
            sb.Append($"<img class=\"logo\" src=\"{Attr(doc.CompanyLogoUrl)}\" alt=\"\">");
        if (!string.IsNullOrWhiteSpace(doc.CompanyName))
            sb.Append($"<div class=\"c b name\">{Enc(doc.CompanyName)}</div>");
        foreach (var line in (doc.CompanyAddressBlock ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0))
            sb.Append($"<div class=\"c\">{Enc(line)}</div>");
        if (!string.IsNullOrWhiteSpace(doc.CompanyPhone))
            sb.Append($"<div class=\"c\">{Enc(doc.CompanyPhone)}</div>");
        if (!string.IsNullOrWhiteSpace(doc.CompanyEmail))
            sb.Append($"<div class=\"c\">{Enc(doc.CompanyEmail)}</div>");

        sb.Append("<hr>");
        if (!string.IsNullOrWhiteSpace(doc.Title))
            sb.Append($"<div class=\"c b name\">{Enc(doc.Title)}</div>");
        foreach (var line in doc.Info)
            sb.Append($"<div>{Enc(line)}</div>");

        foreach (var section in doc.Sections)
        {
            sb.Append("<hr>");
            if (!string.IsNullOrWhiteSpace(section.Heading))
                sb.Append($"<div class=\"b\">{Enc(section.Heading)}</div>");
            sb.Append("<table>");
            foreach (var row in section.Rows)
            {
                var b = row.Bold ? " b" : "";
                sb.Append($"<tr><td class=\"{b.Trim()}\">{Enc(row.Label)}</td><td class=\"a{b}\">{Enc(row.Value)}</td></tr>");
            }
            sb.Append("</table>");
        }

        if (!string.IsNullOrWhiteSpace(doc.Footer))
            sb.Append($"<div class=\"c\" style=\"margin-top:8px;\">{Enc(doc.Footer)}</div>");
        sb.Append("</div>");

        // Pin the page to the content's height (see ReceiptHtmlRenderer), then print.
        sb.Append("<script>(function(){function go(){var el=document.getElementById('rcpt');");
        sb.Append("var mm=Math.ceil(el.getBoundingClientRect().height*25.4/96)+2;");
        sb.Append("var s=document.createElement('style');s.textContent='@page{size:");
        sb.Append(w);
        sb.Append("mm '+mm+'mm;margin:0;}';document.head.appendChild(s);");
        if (autoPrint) sb.Append("setTimeout(function(){window.print();},60);");
        sb.Append("}if(document.readyState==='complete')go();else window.addEventListener('load',go);})();</script>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static string Enc(string? s) => WebUtility.HtmlEncode(s ?? "");
    private static string Attr(string? s) => WebUtility.HtmlEncode(s ?? "").Replace("\"", "&quot;");
}
