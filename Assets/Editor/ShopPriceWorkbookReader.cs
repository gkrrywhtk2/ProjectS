using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

/// <summary>Small, editor-only XLSX reader. Never executes formulas or trusts formula caches.</summary>
public static class ShopPriceWorkbookReader
{
    static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public sealed class Cell
    {
        public string Text = "";
        public bool Formula;
        public bool Error;
    }
    public sealed class Row
    {
        public int Number;
        public string Sheet;
        public readonly Dictionary<string, Cell> Cells = new(StringComparer.Ordinal);
        public string Get(string column)
        {
            if (!Cells.TryGetValue(column, out var cell)) return "";
            if (cell.Formula) throw new InvalidDataException($"{Sheet} {Number}행 [{column}]: 입력 셀은 수식 대신 숫자/값으로 저장하세요. 계산 결과 열의 수식은 사용할 수 있습니다.");
            if (cell.Error) throw new InvalidDataException($"{Sheet} {Number}행 [{column}]: 엑셀 오류 값입니다.");
            return cell.Text.Trim();
        }
        public int Integer(string column, int minimum = 0)
        {
            decimal value = Decimal(column);
            if (value < minimum || value > int.MaxValue || decimal.Truncate(value) != value)
                throw new InvalidDataException($"{Sheet} {Number}행 [{column}]: {minimum} 이상 정수를 입력하세요.");
            return (int)value;
        }
        public decimal Decimal(string column)
        {
            if (!decimal.TryParse(Get(column), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                throw new InvalidDataException($"{Sheet} {Number}행 [{column}]: 숫자를 입력하세요. 빈칸과 0은 다릅니다.");
            return value;
        }
    }

    public static Dictionary<string, List<Row>> Read(byte[] bytes, IDictionary<string, string[]> requiredSheets)
    {
        if (bytes.Length > 16 * 1024 * 1024) throw new InvalidDataException("가격 엑셀은 16MB 이하여야 합니다.");
        using var stream = new MemoryStream(bytes, false);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
        var workbook = Xml(zip, "xl/workbook.xml");
        var relationships = Xml(zip, "xl/_rels/workbook.xml.rels").Root.Elements()
            .ToDictionary(x => (string)x.Attribute("Id"), x => x);
        var stringsEntry = zip.GetEntry("xl/sharedStrings.xml");
        var strings = stringsEntry == null ? Array.Empty<string>() : Xml(zip, stringsEntry.FullName)
            .Root.Elements(S + "si").Select(x => string.Concat(x.Descendants(S + "t").Select(t => t.Value))).ToArray();
        var result = new Dictionary<string, List<Row>>(StringComparer.Ordinal);
        foreach (var sheet in workbook.Descendants(S + "sheet"))
        {
            string name = (string)sheet.Attribute("name");
            if (!requiredSheets.TryGetValue(name, out var columns)) continue;
            if (result.ContainsKey(name)) throw new InvalidDataException("중복 시트: " + name);
            var relation = relationships[(string)sheet.Attribute(R + "id")];
            if ((string)relation.Attribute("TargetMode") == "External") throw new InvalidDataException("외부 시트는 지원하지 않습니다.");
            string target = (string)relation.Attribute("Target");
            var baseUri = new Uri("https://workbook.local/xl/workbook.xml");
            var uri = new Uri(baseUri, target);
            if (uri.Host != baseUri.Host) throw new InvalidDataException("잘못된 시트 경로입니다.");
            var data = Xml(zip, Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/')));
            var headers = new Dictionary<int, string>();
            var rows = new List<Row>();
            bool foundHeader = false;
            foreach (var sourceRow in data.Descendants(S + "sheetData").Elements(S + "row"))
            {
                var cells = new Dictionary<int, Cell>();
                foreach (var element in sourceRow.Elements(S + "c"))
                {
                    string reference = (string)element.Attribute("r");
                    int index = Column(reference);
                    string type = (string)element.Attribute("t");
                    string text = element.Element(S + "v")?.Value ?? "";
                    if (type == "s")
                    {
                        if (!int.TryParse(text, out int position) || position < 0 || position >= strings.Length)
                            throw new InvalidDataException("잘못된 shared string: " + reference);
                        text = strings[position];
                    }
                    else if (type == "inlineStr") text = string.Concat(element.Descendants(S + "t").Select(x => x.Value));
                    if (!cells.TryAdd(index, new Cell { Text = text, Formula = element.Element(S + "f") != null, Error = type == "e" }))
                        throw new InvalidDataException("중복 셀: " + reference);
                }
                if (!foundHeader)
                {
                    if (!cells.Values.Any(x => x.Text == "상품 ID" && !x.Formula)) continue;
                    foreach (var pair in cells)
                        if (columns.Contains(pair.Value.Text))
                        {
                            if (headers.ContainsValue(pair.Value.Text)) throw new InvalidDataException(name + ": 중복 열 " + pair.Value.Text);
                            headers.Add(pair.Key, pair.Value.Text);
                        }
                    foreach (string column in columns)
                        if (!headers.ContainsValue(column)) throw new InvalidDataException(name + ": 필수 열 누락 " + column);
                    foundHeader = true;
                    continue;
                }
                var row = new Row { Number = (int?)sourceRow.Attribute("r") ?? 0, Sheet = name };
                foreach (var header in headers)
                    if (cells.TryGetValue(header.Key, out var cell)) row.Cells.Add(header.Value, cell);
                if (row.Cells.Values.All(x => string.IsNullOrWhiteSpace(x.Text) && !x.Formula)) continue;
                if (rows.Count >= 10000) throw new InvalidDataException(name + ": 상품 행이 너무 많습니다.");
                rows.Add(row);
            }
            if (!foundHeader) throw new InvalidDataException(name + ": 상품 ID 헤더를 찾을 수 없습니다.");
            result.Add(name, rows);
        }
        foreach (string name in requiredSheets.Keys)
            if (!result.ContainsKey(name)) throw new InvalidDataException("필수 시트 누락: " + name);
        return result;
    }
    static int Column(string address)
    {
        int index = 0;
        foreach (char c in address ?? "")
        {
            if (c < 'A' || c > 'Z') break;
            index = checked(index * 26 + c - 'A' + 1);
        }
        if (index < 1 || index > 16384) throw new InvalidDataException("잘못된 셀 주소: " + address);
        return index;
    }
    static XDocument Xml(ZipArchive zip, string path)
    {
        var entry = zip.GetEntry(path) ?? throw new InvalidDataException("XLSX 파일 누락: " + path);
        if (entry.Length > 32 * 1024 * 1024) throw new InvalidDataException("XLSX 데이터가 너무 큽니다: " + path);
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 32 * 1024 * 1024 });
        return XDocument.Load(reader);
    }
}
