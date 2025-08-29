using System.Globalization;
using ClosedXML.Excel;

namespace SayaxTaskApi;

public class ExcelLoader
{
    private readonly string _path;
    private static readonly CultureInfo Tr = new("tr-TR"); // excel'deki ondalık ayırıcı için (tr formatı)
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture; // fazladan koruma için konuldu, bu task için şart değil dosyadaki ondalık ayırıcı tr formatında olduğu için 

    public ExcelLoader(string path) => _path = path;

    public (List<Meter> meters, List<Consumption> consumptions, List<HourlyPrice> hourlyPtf, PriceBook priceBook) LoadAll()
    {
        using var wb = new XLWorkbook(_path);

        var meters = LoadMeters(wb);
        var consumptions = LoadConsumptions(wb);
        var (ptf, priceBook) = LoadPrices(wb);

        return (meters, consumptions, ptf, priceBook);
    }

    // sayaç bilgileri
    private static List<Meter> LoadMeters(XLWorkbook wb)
    {
        var ws = wb.Worksheet("Sayac Bilgileri");
        var list = new List<Meter>();

        var lastRow = ws.LastRowUsed().RowNumber();
        for (int r = 2; r <= lastRow; r++)
        {
            string sayac = ws.Cell(r, 1).GetString().Trim();
            if (string.IsNullOrWhiteSpace(sayac)) continue;

            string saleText = ws.Cell(r, 2).GetString().Trim();
            string commText = ws.Cell(r, 3).GetString().Trim();
            decimal btv = CellToDecimal(ws.Cell(r, 4));             
            decimal kdv = CellToDecimal(ws.Cell(r, 5));             
            string tariff = ws.Cell(r, 6).GetString().Trim();
            string muni = ws.Cell(r, 7).GetString().Trim();

            var m = new Meter
            {
                MeterNo = sayac,
                SaleMethod = ParseSaleMethod(saleText),
                TariffName = string.IsNullOrWhiteSpace(tariff) ? "Sanayi" : tariff,
                BtvRate = btv,
                KdvRate = kdv,
                Municipality = muni
            };

            // komisyon - indirim - tl(mwh) ayrımı
            if (!string.IsNullOrWhiteSpace(commText) || ws.Cell(r, 3).DataType == XLDataType.Number)
            {
                var commCell = ws.Cell(r, 3);
                var txt = commText?.Trim() ?? string.Empty;

                // hücre numerik olabilir (5 veya 0.05 gibi)
                decimal? commNumeric = null;
                if (commCell.DataType == XLDataType.Number)
                    commNumeric = (decimal)commCell.GetDouble();
                else
                {
                    var cleaned = txt.Replace(" ", "");
                    cleaned = cleaned.Replace("TL", "", StringComparison.OrdinalIgnoreCase);
                    cleaned = cleaned.Replace("₺", "");

                    if (decimal.TryParse(cleaned.Replace("%", ""), NumberStyles.Any,
                            CultureInfo.InvariantCulture, out var dIv))
                        commNumeric = dIv;
                    else if (decimal.TryParse(cleaned.Replace("%", ""), NumberStyles.Any,
                                 new CultureInfo("tr-TR"), out var dTr))
                        commNumeric = dTr;
                }

                // yüzde işareti var mı kontrolü
                bool looksPercent = txt.Contains("%", StringComparison.OrdinalIgnoreCase);

                switch (m.SaleMethod)
                {
                    case SaleMethod.TariffMinusPercentDiscount:
                    {
                        // S3
                        if (looksPercent)
                        {
                            m.DiscountRate = ParsePercentAsDecimal(txt); // "%5" -> 0.05
                        }
                        else if (commNumeric.HasValue)
                        {
                            // 5   -> 0.05,   0.05 -> 0.05
                            m.DiscountRate = (commNumeric.Value > 1m)
                                ? commNumeric.Value / 100m
                                : commNumeric.Value;
                        }

                        break;
                    }

                    case SaleMethod.PtfYekPercentCommission:
                    {
                        // S1
                        if (looksPercent)
                        {
                            m.ComissionRate = ParsePercentAsDecimal(txt); // "%5" -> 0.05
                        }
                        else if (commNumeric.HasValue)
                        {
                            // 5   -> 0.05,   0.05 -> 0.05
                            m.ComissionRate = (commNumeric.Value > 1m)
                                ? commNumeric.Value / 100m
                                : commNumeric.Value;
                        }

                        break;
                    }

                    case SaleMethod.PtfYekPlusFlatCommissionTL:
                    default:
                    {
                        // S2
                        if (looksPercent)
                        {
                            m.ComissionFlatTLPerMwh = 0m;
                        }
                        else if (commNumeric.HasValue)
                        {
                            m.ComissionFlatTLPerMwh = commNumeric.Value; 
                        }
                        else
                        {
                            m.ComissionFlatTLPerMwh = ParseMoney(txt
                                .Replace("/MWh", "", StringComparison.OrdinalIgnoreCase)
                                .Replace("MWh", "", StringComparison.OrdinalIgnoreCase));
                        }

                        break;
                    }
                }
            }

            list.Add(m);
        }

        return list;
    }

    // tüketimler
    private static List<Consumption> LoadConsumptions(XLWorkbook wb)
    {
        var list = new List<Consumption>();
        foreach (var name in new[] { "S1 Tuketim", "S2 Tuketim", "S3 Tuketim" })
        {
            if (!wb.TryGetWorksheet(name, out var ws)) continue;
            var lastRow = ws.LastRowUsed().RowNumber();
            for (int r = 2; r <= lastRow; r++)
            {
                var meter = ws.Cell(r, 1).GetString().Trim(); // Sayac_No
                var dateCell = ws.Cell(r, 2); // tarih (gün)
                
                DateTime date;
                
                if (!TryGetDateTime(dateCell, out date))
                    throw new InvalidDataException($"'{ws.Name}'!R{r}C2 tarih okunamadı: '{dateCell.GetString()}'");
                
                // saat (genelde 1...24)
                int hour1;
                var hourCell = ws.Cell(r, 3);
                
                if (hourCell.DataType == XLDataType.Number)
                    hour1 = (int)hourCell.GetDouble();
                
                else if (!int.TryParse(hourCell.GetString(), out hour1))
                    throw new InvalidOperationException($"'{ws.Name}'!R{r}C3 saat okunamadı: '{hourCell.GetString()}'");
                
                // tüketim (mwh)
                decimal mwh;
                var mwhCell = ws.Cell(r, 4);
                
                if (mwhCell.DataType == XLDataType.Number)
                    mwh = (decimal)mwhCell.GetDouble();
                
                else if (!decimal.TryParse(CleanMoney(mwhCell.GetString()),
                             NumberStyles.Any, CultureInfo.InvariantCulture, out mwh) &&
                         !decimal.TryParse(CleanMoney(mwhCell.GetString()), NumberStyles.Any, new CultureInfo("tr-TR"),
                             out mwh))
                    throw new InvalidOperationException(
                        $"'{ws.Name}'!R{r}C4 tüketim (MWh) okunamadı: '{mwhCell.GetString()}'");

                // saat 1 → 00:00 
                var h = Math.Max(0, hour1 - 1);
                var when = new DateTime(date.Year, date.Month, date.Day, h, 0, 0);

                list.Add(new Consumption { MeterNo = meter, When = when, Mwh = mwh });
            }
        }

        return list;
    }

    // fiyat bilgileri (ptf saatlik ve sabit birimler tek sayfada)
    private static (List<HourlyPrice> ptf, PriceBook priceBook) LoadPrices(XLWorkbook wb)
    {
        var ws = wb.Worksheet("Fiyat Bilgileri");
        var ptfList = new List<HourlyPrice>();
        var book = new PriceBook();

        /*
         bu sayfada hem saatlik ptf değerleri tablo gibi geliyor, hem de "YEK 300 TL" gibi satırlar var
         strateji: her satırı tarayıp datetime + numeric görürsek ptf listesine ekle, string içinde anahtar kelime geçiyorsa sabit fiyatı set et. 
         */
        var lastRow = ws.LastRowUsed().RowNumber();
        var lastCol = ws.LastColumnUsed().ColumnNumber();

        for (int r = 1; r <= lastRow; r++)
        {
            // 1 - ptf satırını bulma -> ilk 2 hücre date ve decimal ise ptf satırı
            var c1 = ws.Cell(r, 1);
            var c2 = ws.Cell(r, 2);

            if (TryGetDateTime(c1, out var when) && TryGetDecimal(c2, out var ptfVal))
            {
                // normalize: tam saate indir
                var norm = new DateTime(when.Year, when.Month, when.Day, when.Hour, 0, 0);
                ptfList.Add(new HourlyPrice { When = norm, PtfTlPerMwh = ptfVal });
            }

            // 2 - sabit fiyatlar
            for (int c = 1; c <= lastCol; c++)
            {
                var txt = ws.Cell(r, c).GetString().Trim();
                if (string.IsNullOrWhiteSpace(txt)) continue;

                if (txt.Contains("YEK", StringComparison.OrdinalIgnoreCase))
                    book.YekTlPerMWh = TryFindMoneyRight(ws, r, c);

                else if (txt.Contains("Sanayi Enerji", StringComparison.OrdinalIgnoreCase))
                    book.SanayiEnergyTlPerMWh = TryFindMoneyRight(ws, r, c);

                else if (txt.Contains("Ticarethane Enerji", StringComparison.OrdinalIgnoreCase))
                    book.TicarethaneEnergyTlPerMWh = TryFindMoneyRight(ws, r, c);

                else if (txt.Contains("Sanayi Dağıtım", StringComparison.OrdinalIgnoreCase)
                         || txt.Contains("Sanayi Dagitim", StringComparison.OrdinalIgnoreCase))
                    book.SanayiDistributionTlPerMWh = TryFindMoneyRight(ws, r, c);

                else if (txt.Contains("Ticarethane Dağıtım", StringComparison.OrdinalIgnoreCase)
                         || txt.Contains("Ticarethane Dagitim", StringComparison.OrdinalIgnoreCase))
                    book.TicarethaneDistributionTlPerMWh = TryFindMoneyRight(ws, r, c);
            }
        }

        
        if (!ptfList.Any()) throw new InvalidOperationException("PTF listesi boş geldi.");
        if (book.YekTlPerMWh == 0) throw new InvalidOperationException("YEK fiyatı 0 geldi.");
        if (book.SanayiEnergyTlPerMWh == 0 || book.TicarethaneEnergyTlPerMWh == 0)
            throw new InvalidOperationException("Enerji fiyatlarından biri 0 geldi.");
        if (book.SanayiDistributionTlPerMWh == 0 || book.TicarethaneDistributionTlPerMWh == 0)
            throw new InvalidOperationException("Dağıtım fiyatlarından biri 0 geldi.");

        return (ptfList, book);
    }

    // helper metodlar
    private static bool TryGetDateTime(IXLCell cell, out DateTime value)
    {
        if (cell.DataType == XLDataType.DateTime)
        {
            value = cell.GetDateTime();
            return true;
        }

        if (DateTime.TryParse(cell.GetString(), Tr, DateTimeStyles.AssumeLocal, out value)) return true;
        if (DateTime.TryParse(cell.GetString(), Inv, DateTimeStyles.AssumeLocal, out value)) return true;
        value = default;
        return false;
    }

    private static SaleMethod ParseSaleMethod(string s)
    {
        s = s.ToLower(Tr);
        if (s.Contains("tarife") && s.Contains("indir")) return SaleMethod.TariffMinusPercentDiscount;
        if (s.Contains("ptf") && s.Contains("yek") && s.Contains("%")) return SaleMethod.PtfYekPercentCommission;

        return SaleMethod.PtfYekPlusFlatCommissionTL;
    }

    private static bool TryGetDecimal(IXLCell cell, out decimal value)
    {
        if (cell.DataType == XLDataType.Number)
        {
            value = (decimal)cell.GetDouble();
            return true;
        }

        var cleaned = CleanMoney(cell.GetString());
        return decimal.TryParse(cleaned, NumberStyles.Any, Inv, out value)
               || decimal.TryParse(cleaned, NumberStyles.Any, Tr, out value);
    }
    
    private static decimal TryFindMoneyRight(IXLWorksheet ws, int r, int c)
    {
        var cell = ws.Cell(r, c + 1);
        if (cell.DataType == XLDataType.Number)
            return (decimal)cell.GetDouble();

        var txt = cell.GetString();
        if (!string.IsNullOrWhiteSpace(txt))
        {
            var clean = CleanMoney(txt);
            if (decimal.TryParse(clean, NumberStyles.Any, Inv, out var d) ||
                decimal.TryParse(clean, NumberStyles.Any, Tr, out d))
                return d;
        }
        return 0m;
    }

    private static string CleanMoney(string s)
        => s.Replace("TL", "", StringComparison.OrdinalIgnoreCase).Trim();

    private static decimal ParseMoney(string s)
        => decimal.Parse(CleanMoney(s), NumberStyles.Any, Inv);

    private static decimal ParsePercentAsDecimal(string s)
    {
        s = s.Replace("%", "").Trim();
        if (decimal.TryParse(s, NumberStyles.Any,
                CultureInfo.InvariantCulture, out var d) ||
            decimal.TryParse(s, NumberStyles.Any,
                new CultureInfo("tr-TR"), out d))
            return d / 100m;

        throw new InvalidOperationException($"Yüzde parse edilemedi: '{s}'");
    }

    private static decimal CellToDecimal(IXLCell cell)
    {
        if (cell.DataType == XLDataType.Number)
            return (decimal)cell.GetDouble();

        var raw = cell.GetString().Trim();
        if (string.IsNullOrWhiteSpace(raw)) return 0m;

        // "%1" -> 0.01
        if (raw.Contains('%'))
        {
            raw = raw.Replace("%", "").Trim();
            if (decimal.TryParse(raw, NumberStyles.Any, Inv, out var p) ||
                decimal.TryParse(raw, NumberStyles.Any, Tr, out p))
                return p / 100m;
        }

        if (decimal.TryParse(raw, NumberStyles.Any, Inv, out var d) ||
            decimal.TryParse(raw, NumberStyles.Any, Tr, out d))
            return d;

        throw new InvalidOperationException($"Decimal parse edilemedi: '{cell.Address}' = '{raw}'");
    }
}