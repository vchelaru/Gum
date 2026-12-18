using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Gum.Localization;

// Gum reads CSV itself instead of depending on a CSV library. Every game that ships Gum must carry
// the licence of each runtime dependency and pays for its size, which web builds feel most, and
// localization only needs plain RFC 4180 reading.
/// <summary>
/// Reads RFC 4180 CSV one record at a time: quoted cells may hold commas, line breaks and <c>""</c>
/// escapes, spaces and tabs outside quotes are trimmed, and blank lines are skipped. A quote inside
/// an unquoted cell is kept as text; a quoted cell that is not closed properly throws
/// <see cref="FormatException"/>.
/// </summary>
internal sealed class CsvReader
{
    private readonly TextReader _reader;
    private readonly StringBuilder _field;

    public CsvReader(TextReader reader)
    {
        _reader = reader;
        _field = new StringBuilder();
    }

    /// <summary>
    /// The 1-based row of the record last read. Blank lines count as rows; line breaks inside a
    /// quoted cell do not.
    /// </summary>
    public int Row { get; private set; }

    /// <summary>Returns the next record's cells, or null at the end of the input.</summary>
    public List<string>? ReadRow()
    {
        while (_reader.Peek() != -1)
        {
            Row++;
            if (TryReadLineEnd())
            {
                continue;
            }

            List<string> fields = new List<string>();
            bool endOfRecord;
            do
            {
                fields.Add(ReadField(out endOfRecord));
            } while (!endOfRecord);
            return fields;
        }
        return null;
    }

    // Reads one cell plus the comma or line end that follows it.
    private string ReadField(out bool endOfRecord)
    {
        _field.Clear();
        SkipSpacesAndTabs();

        if (_reader.Peek() != '"')
        {
            while (true)
            {
                int c = _reader.Peek();
                if (c == ',')
                {
                    _reader.Read();
                    endOfRecord = false;
                    return _field.ToString().TrimEnd(' ', '\t');
                }
                if (c == -1 || TryReadLineEnd())
                {
                    endOfRecord = true;
                    return _field.ToString().TrimEnd(' ', '\t');
                }
                _field.Append((char)_reader.Read());
            }
        }

        _reader.Read();
        while (true)
        {
            int c = _reader.Read();
            if (c == -1)
            {
                throw Malformed();
            }
            if (c == '"')
            {
                if (_reader.Peek() != '"')
                {
                    break;
                }
                _reader.Read();
            }
            _field.Append((char)c);
        }

        SkipSpacesAndTabs();
        int next = _reader.Peek();
        if (next == ',')
        {
            _reader.Read();
            endOfRecord = false;
        }
        else if (next == -1 || TryReadLineEnd())
        {
            endOfRecord = true;
        }
        else
        {
            throw Malformed();
        }
        return _field.ToString();
    }

    private void SkipSpacesAndTabs()
    {
        while (_reader.Peek() == ' ' || _reader.Peek() == '\t')
        {
            _reader.Read();
        }
    }

    // Consumes CRLF, LF or CR if one is next.
    private bool TryReadLineEnd()
    {
        int c = _reader.Peek();
        if (c == '\n')
        {
            _reader.Read();
            return true;
        }
        if (c == '\r')
        {
            _reader.Read();
            if (_reader.Peek() == '\n')
            {
                _reader.Read();
            }
            return true;
        }
        return false;
    }

    private FormatException Malformed() =>
        new FormatException($"Malformed quoted CSV cell on row {Row}: \"{_field}");
}
