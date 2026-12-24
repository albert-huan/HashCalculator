using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Text;

namespace HashCalculator;

/// <summary>
/// 把二维表数据渲染成剪贴板用的两种表达：制表符分隔纯文本与 CF_HTML 表格。<br/>
/// 数据源必须是结构化单元格，不能把模板生成的整行文本再按制表符拆开，
/// 否则文件名里的制表符/换行会串列。
/// </summary>
internal static class WordTableClipboard
{
    private const string HtmlHeaderFormat =
        "Version:0.9\r\n" +
        "StartHTML:{0:D10}\r\n" +
        "EndHTML:{1:D10}\r\n" +
        "StartFragment:{2:D10}\r\n" +
        "EndFragment:{3:D10}\r\n" +
        "StartSelection:{2:D10}\r\n" +
        "EndSelection:{3:D10}\r\n";

    private const string HtmlPrefix =
        "<html><head><meta charset=\"utf-8\"></head><body><!--StartFragment-->";
    private const string HtmlSuffix = "<!--EndFragment--></body></html>";

    /// <summary>
    /// 生成 TSV 与 CF_HTML 字符串。headers 为空时不输出表头，只输出数据行。<br/>
    /// columnWidthPercents 非空时按百分比固定各列宽度，并让表格宽度适应页面正文宽度（如 A4 纵向），
    /// 避免长哈希值或文件名把表格撑出页边距。
    /// </summary>
    public static void Build(IReadOnlyList<string> headers, IReadOnlyList<string[]> rows,
        out string plainText, out string html, IReadOnlyList<string> columnWidthPercents = null)
    {
        bool hasHeaders = headers != null && headers.Count > 0;
        bool hasWidths = columnWidthPercents != null && columnWidthPercents.Count > 0;
        StringBuilder plain = new StringBuilder();
        if (hasHeaders)
        {
            string[] plainHeaders = new string[headers.Count];
            for (int i = 0; i < headers.Count; ++i)
            {
                string header = headers[i] ?? string.Empty;
                // 表头内的显式换行只用于 HTML 单元格内折行，TSV 单行表头中去掉以免破坏行列结构
                plainHeaders[i] = header.Replace("\r\n", string.Empty)
                    .Replace("\r", string.Empty).Replace("\n", string.Empty).Replace('\t', ' ');
            }
            plain.AppendLine(string.Join("\t", plainHeaders));
        }
        foreach (string[] row in rows)
        {
            string[] cells = new string[row.Length];
            for (int i = 0; i < row.Length; ++i)
            {
                // 单元格内的制表符与换行替换为空格，避免破坏 TSV 的列/行结构
                cells[i] = FlattenCell(row[i]);
            }
            plain.AppendLine(string.Join("\t", cells));
        }
        plainText = plain.ToString().TrimEnd('\r', '\n');

        StringBuilder fragment = new StringBuilder();
        fragment.Append("<table border=\"1\" cellspacing=\"0\" cellpadding=\"4\" width=\"100%\" ");
        fragment.Append("style=\"border-collapse:collapse;width:100%;max-width:100%;");
        if (hasWidths)
        {
            fragment.Append("table-layout:fixed;mso-table-layout-alt:fixed;");
        }
        fragment.Append("mso-table-lspace:0pt;mso-table-rspace:0pt;");
        fragment.Append("font-family:'Microsoft YaHei';font-size:10.5pt\">");
        if (hasWidths)
        {
            fragment.Append("<colgroup>");
            foreach (string width in columnWidthPercents)
            {
                fragment.Append("<col style=\"width:");
                fragment.Append(WebUtility.HtmlEncode(width));
                fragment.Append("\" />");
            }
            fragment.Append("</colgroup>");
        }
        if (hasHeaders)
        {
            fragment.Append("<thead><tr>");
            for (int i = 0; i < headers.Count; ++i)
            {
                string width = hasWidths && i < columnWidthPercents.Count ?
                    columnWidthPercents[i] : null;
                fragment.Append("<th");
                if (width != null)
                {
                    fragment.Append(" width=\"");
                    fragment.Append(WebUtility.HtmlEncode(width));
                    fragment.Append('"');
                }
                fragment.Append(" style=\"background-color:#F2F2F2;text-align:center;");
                fragment.Append("vertical-align:middle;word-break:break-all;");
                if (width != null)
                {
                    fragment.Append("width:");
                    fragment.Append(WebUtility.HtmlEncode(width));
                    fragment.Append(';');
                }
                fragment.Append("\">");
                fragment.Append(HtmlCell(headers[i]));
                fragment.Append("</th>");
            }
            fragment.Append("</tr></thead>");
        }
        fragment.Append("<tbody>");
        foreach (string[] row in rows)
        {
            fragment.Append("<tr>");
            for (int i = 0; i < row.Length; ++i)
            {
                string width = hasWidths && i < columnWidthPercents.Count ?
                    columnWidthPercents[i] : null;
                // 长哈希值允许在单元格内折行，避免把 Word 表格撑出页面
                fragment.Append("<td");
                if (width != null)
                {
                    fragment.Append(" width=\"");
                    fragment.Append(WebUtility.HtmlEncode(width));
                    fragment.Append('"');
                }
                fragment.Append(" style=\"vertical-align:top;word-break:break-all;");
                if (width != null)
                {
                    fragment.Append("width:");
                    fragment.Append(WebUtility.HtmlEncode(width));
                    fragment.Append(';');
                }
                fragment.Append("\">");
                fragment.Append(HtmlCell(row[i]));
                fragment.Append("</td>");
            }
            fragment.Append("</tr>");
        }
        fragment.Append("</tbody></table>");
        html = WrapHtmlFragment(fragment.ToString());
    }

    private static string FlattenCell(string value)
    {
        return value?.Replace('\t', ' ').Replace("\r", " ").Replace("\n", " ") ?? string.Empty;
    }

    /// <summary>
    /// 生成 RTF 表格。Word 粘贴时优先取 RTF，其 <c>\cellx</c> 以 twips（1/20 磅）固定各列右边界，
    /// 表格因此不会像 HTML 那样被 Word 改成"根据内容自动调整"。<br/>
    /// 各列宽度之和即表格宽度，应取目标页面正文宽度（A4 纵向、左右 3.18cm 页边距约 8306 twips），
    /// 这样粘贴后既不变形也不会超出页面。列宽数量不足的行按已有列补齐，超出的单元格丢弃。
    /// </summary>
    public static string BuildRtf(IReadOnlyList<string> headers, IReadOnlyList<string[]> rows,
        IReadOnlyList<int> columnWidthsTwips)
    {
        if (columnWidthsTwips == null || columnWidthsTwips.Count == 0)
        {
            return null;
        }
        int columns = columnWidthsTwips.Count;
        int[] boundaries = new int[columns];
        int accumulated = 0;
        for (int i = 0; i < columns; ++i)
        {
            accumulated += Math.Max(1, columnWidthsTwips[i]);
            boundaries[i] = accumulated;
        }
        StringBuilder rtf = new StringBuilder();
        rtf.Append("{\\rtf1\\ansi\\ansicpg936\\deff0\r\n");
        rtf.Append("{\\fonttbl{\\f0\\fnil\\fcharset134 Microsoft YaHei;}}\r\n");
        rtf.Append("{\\colortbl;\\red0\\green0\\blue0;\\red242\\green242\\blue242;}\r\n");
        // \fs21 即 10.5 磅（五号）
        rtf.Append("\\uc1\\fs21\r\n");
        if (headers != null && headers.Count > 0)
        {
            AppendRtfRowDefinition(rtf, boundaries, header: true);
            for (int i = 0; i < columns; ++i)
            {
                AppendRtfCell(rtf, i < headers.Count ? headers[i] : string.Empty, header: true);
            }
            rtf.Append("\\row\r\n");
        }
        foreach (string[] row in rows)
        {
            AppendRtfRowDefinition(rtf, boundaries, header: false);
            for (int i = 0; i < columns; ++i)
            {
                AppendRtfCell(rtf, i < row.Length ? row[i] : string.Empty, header: false);
            }
            rtf.Append("\\row\r\n");
        }
        rtf.Append("\\pard\\par\r\n}\r\n");
        return rtf.ToString();
    }

    private static void AppendRtfRowDefinition(StringBuilder rtf, int[] boundaries, bool header)
    {
        // \trgaph108：单元格左右内边距各 108 twips（5.4 磅）；\trleft0：表格从正文左边界起
        rtf.Append("\\trowd\\trgaph108\\trleft0");
        if (header)
        {
            // 表头行跨页时重复
            rtf.Append("\\trhdr");
        }
        rtf.Append("\r\n");
        foreach (int boundary in boundaries)
        {
            rtf.Append("\\clbrdrt\\brdrs\\brdrw10\\clbrdrl\\brdrs\\brdrw10");
            rtf.Append("\\clbrdrb\\brdrs\\brdrw10\\clbrdrr\\brdrs\\brdrw10\\clvertalc");
            if (header)
            {
                // 调色板第 2 项（浅灰）作表头底色
                rtf.Append("\\clcbpat2");
            }
            rtf.Append("\\cellx");
            rtf.Append(boundary.ToString(CultureInfo.InvariantCulture));
            rtf.Append("\r\n");
        }
    }

    private static void AppendRtfCell(StringBuilder rtf, string value, bool header)
    {
        rtf.Append(header ? "\\pard\\intbl\\qc\\fs21\\b " : "\\pard\\intbl\\ql\\fs21 ");
        rtf.Append(EscapeRtf(value));
        if (header)
        {
            rtf.Append("\\b0");
        }
        rtf.Append("\\cell\r\n");
    }

    private static string EscapeRtf(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }
        StringBuilder escaped = new StringBuilder(value.Length);
        foreach (char character in value)
        {
            switch (character)
            {
                case '\\':
                    escaped.Append("\\\\");
                    break;
                case '{':
                    escaped.Append("\\{");
                    break;
                case '}':
                    escaped.Append("\\}");
                    break;
                case '\r':
                    // 换行统一交给下一条 \n 处理
                    break;
                case '\n':
                    escaped.Append("\\line ");
                    break;
                case '\t':
                    escaped.Append("\\tab ");
                    break;
                default:
                    if (character < 128)
                    {
                        escaped.Append(character);
                    }
                    else
                    {
                        // 非 ASCII 一律用带符号的 16 位码位转义，兼容 \ansicpg936
                        int code = character > 32767 ? character - 65536 : character;
                        escaped.Append("\\u");
                        escaped.Append(code.ToString(CultureInfo.InvariantCulture));
                        escaped.Append('?');
                    }
                    break;
            }
        }
        return escaped.ToString();
    }

    private static string HtmlCell(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }
        return WebUtility.HtmlEncode(value)
            .Replace("\r\n", "<br>")
            .Replace("\r", "<br>")
            .Replace("\n", "<br>")
            .Replace("\t", "&nbsp;&nbsp;&nbsp;&nbsp;");
    }

    /// <summary>
    /// CF_HTML 的偏移一律按 UTF-8 字节数计算（表头是 ASCII，正文可能含中文），
    /// 片段边界标记必须放在 StartFragment / EndFragment 之间。
    /// </summary>
    private static string WrapHtmlFragment(string fragment)
    {
        string dummy = string.Format(CultureInfo.InvariantCulture, HtmlHeaderFormat, 0, 0, 0, 0);
        int startHtml = Encoding.UTF8.GetByteCount(dummy);
        int startFragment = startHtml + Encoding.UTF8.GetByteCount(HtmlPrefix);
        int endFragment = startFragment + Encoding.UTF8.GetByteCount(fragment);
        int endHtml = endFragment + Encoding.UTF8.GetByteCount(HtmlSuffix);
        string header = string.Format(CultureInfo.InvariantCulture, HtmlHeaderFormat,
            startHtml, endHtml, startFragment, endFragment);
        return header + HtmlPrefix + fragment + HtmlSuffix;
    }
}
