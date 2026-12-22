// FileTagger: add and remove tags in file names.
// Copyright (C) 2026 Craig
// SPDX-License-Identifier: GPL-3.0-or-later
// Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.

using System.Text;

namespace FileTagger.Core;

/// <summary>
/// A small, strict reader for comma-separated values (RFC 4180), as saved by Excel, Google Sheets
/// or LibreOffice:
///   - fields are separated by commas and rows by line breaks (\n or \r\n);
///   - a field may be wrapped in double quotes, which lets it contain commas, and "" inside quotes
///     stands for one double quote: "Smith, Jones ""Live""" reads as  Smith, Jones "Live".
/// A byte-order mark at the start (added by Excel) is skipped. Nothing in a field is ever
/// interpreted: no formulas, no escapes beyond "", no type conversion. Every field is plain text
/// that the caller then checks against its own allow-list.
/// </summary>
public static class Csv
{
    /// <summary>Splits the text into rows of fields.</summary>
    public static List<List<string>> ReadRows(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool inQuotes = false;
        int i = text.Length > 0 && text[0] == '\uFEFF' ? 1 : 0;   // byte-order mark

        void EndField() { row.Add(field.ToString()); field.Clear(); }
        void EndRow() { EndField(); rows.Add(row); row = []; }

        for (; i < text.Length; i++)
        {
            char c = text[i];
            if (inQuotes)
            {
                if (c != '"')
                    field.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');   // "" inside quotes = one quote
                    i++;
                }
                else
                    inQuotes = false;
            }
            else if (c == '"' && field.Length == 0)
                inQuotes = true;
            else if (c == ',')
                EndField();
            else if (c == '\n')
                EndRow();
            else if (c == '\r')
            {
                // \r\n is one line break; a lone \r is treated as one too.
                if (i + 1 < text.Length && text[i + 1] == '\n') i++;
                EndRow();
            }
            else
                field.Append(c);
        }

        // Last row, unless the text ended with a line break.
        if (field.Length > 0 || row.Count > 0 || inQuotes)
            EndRow();
        return rows;
    }
}
