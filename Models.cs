namespace SayaxTaskApi;

public enum SaleMethod
{
    PtfYekPercentCommission,         // S1: (ptf + yek) %komisyon
    PtfYekPlusFlatCommissionTL,      // S2: ptf + yek +  komisyon(TL/Mwh)
    TariffMinusPercentDiscount,     // S3: tarife - %indirim
}

public class Meter
{
    public string MeterNo { get; set; } = "";
    public SaleMethod SaleMethod { get; set; }
    
    // komisyon - indirim alanları, kullanılmayanlar 0 bırakılacak
    public decimal? ComissionRate { get; set; }             // örn: 0.05 (%5) - S1
    public decimal? ComissionFlatTLPerMwh { get; set; }     // örn: 20 TL/Mwh - S2
    public decimal? DiscountRate { get; set; }              // örn: 0.03 (%3) - S3

    public string TariffName { get; set; } = "";        // "Sanayi" / "Ticarethane"
    public decimal BtvRate { get; set; }                // örn: 0.01 (%1)
    public decimal KdvRate { get; set; }                // örn: 0.10 (%10)
    public string Municipality { get; set; } = "";
}

public class Consumption    // saatlik tüketim verisi 
{
    public string MeterNo { get; set; } = "";
    public DateTime When { get; set; }
    public decimal Mwh { get; set; }
}

public class HourlyPrice    // saatlik ptf verisi
{
    public DateTime When { get; set; }
    public decimal PtfTlPerMwh { get; set; }
}

public class PriceBook      // sabit birim fiyatlar (aylık)
{
    public decimal YekTlPerMWh { get; set; }
    public decimal SanayiEnergyTlPerMWh { get; set; }
    public decimal TicarethaneEnergyTlPerMWh { get; set; }
    public decimal SanayiDistributionTlPerMWh { get; set; }
    public decimal TicarethaneDistributionTlPerMWh { get; set; }
}

public class InvoiceBreakdown
{
    public string MeterNo { get; set; } = "";
    public string Municipality { get; set; } = "";
    public decimal TotalConsumptionMwh { get; set; }

    public decimal Energy { get; set; }             // sadece enerji
    public decimal Comission { get; set; }
    public decimal Distribution { get; set; }
    public decimal Btv { get; set; }                // sadece enerji üzerinden
    public decimal Kdv { get; set; }                // hepsinin üstünden
    public decimal GrandTotal { get; set; }
}

public class MunicipalityTotal
{
    public string Municipality { get; set; } = "";
    public decimal TotalBtv { get; set; }
}