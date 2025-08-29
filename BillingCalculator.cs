using System.Collections;

namespace SayaxTaskApi;

public class BillingCalculator
{
    private readonly IEnumerable<HourlyPrice> _ptf;
    private readonly PriceBook _priceBook;

    public BillingCalculator(IEnumerable<HourlyPrice> ptf, PriceBook priceBook)
    {
        _ptf = ptf;
        _priceBook = priceBook;
    }

    public InvoiceBreakdown Calculate(Meter meter, IEnumerable<Consumption> consumptions)
    {
        var list = consumptions.Where(c => c.MeterNo == meter.MeterNo).ToList();

        var totalMwh = list.Sum(c => c.Mwh);

        decimal energy = 0m;
        decimal commission = 0m;

        switch (meter.SaleMethod)
        {
            case SaleMethod.PtfYekPercentCommission: // S1
                energy = Energy_PtfYek(meter, list);
                if (meter.ComissionRate is not null)
                    commission = Round2(energy * meter.ComissionRate.Value);
                break;

            case SaleMethod.PtfYekPlusFlatCommissionTL: // S2
                var res = Energy_PtfYek_FlatTL(meter, list);    // (energy, comission)
                energy = res.energy;                                            // sadece ptf + yek
                commission = res.comission;                                     // tl/mwh * toplam mwh
                break;

            case SaleMethod.TariffMinusPercentDiscount: // S3
                energy = Energy_TariffMinusDiscount(meter, totalMwh);
                break;
        }

        // dağıtım - tarife grubuna göre
        var distUnit = meter.TariffName.Equals("Sanayi", StringComparison.OrdinalIgnoreCase)
            ? _priceBook.SanayiDistributionTlPerMWh
            : _priceBook.TicarethaneDistributionTlPerMWh;

        var distribution = Round2(distUnit * totalMwh);

        // btv - sadece enerji üzerinden
        var btv = Round2(energy * meter.BtvRate);

        // kdv - hepsinin üstünden
        var kdvBase = energy + commission + distribution + btv;
        var kdv = Round2(kdvBase * meter.KdvRate);

        var grandTotal = Round2(kdvBase + kdv);

        return new InvoiceBreakdown
        {
            MeterNo = meter.MeterNo,
            Municipality = meter.Municipality,
            TotalConsumptionMwh = Round3(totalMwh),
            Energy = energy,
            Comission = commission,
            Distribution = distribution,
            Btv = btv,
            Kdv = kdv,
            GrandTotal = grandTotal
        };
    }

    //(ptf + yek) saatlik çarp ve topla
    private decimal Energy_PtfYek(Meter meter, List<Consumption> list)
    {
        var (energy, _) = ComputeBaseEnergyAndTotalMwh(meter, list);
        return energy;
    }
    
    // ptf + yek + flat(tl/mwh)
    private (decimal energy, decimal comission) Energy_PtfYek_FlatTL(
        Meter meter, List<Consumption> list)
    {
        var flat = meter.ComissionFlatTLPerMwh ?? 0m;
        var (energy, totalMwh) = ComputeBaseEnergyAndTotalMwh(meter, list);

        var comission = Round2(totalMwh * flat);
        return (energy, comission);
    }
    
    // tarife - %indirim
    private decimal Energy_TariffMinusDiscount(Meter meter, decimal totalMwh)
    {
        var baseTariff = meter.TariffName.Equals("Sanayi", StringComparison.OrdinalIgnoreCase)
            ? _priceBook.SanayiEnergyTlPerMWh
            : _priceBook.TicarethaneEnergyTlPerMWh;

        var discount = meter.DiscountRate ?? 0m;
        var unit = baseTariff * (1 - discount);

        return Round2(unit * totalMwh);
    }
    
    
    // helper metodlar
    private decimal ResolvePtfValue(DateTime when)
    {
        var norm = new DateTime(when.Year, when.Month, when.Day, when.Hour, 0, 0);

        // 1) tam tarih + saat
        var exact = _ptf.FirstOrDefault(p =>
            p.When.Year  == norm.Year  &&
            p.When.Month == norm.Month &&
            p.When.Day   == norm.Day   &&
            p.When.Hour  == norm.Hour);

        if (exact is not null) return exact.PtfTlPerMwh;

        // 2) saat bazlı fallback
        var ptfByHour = _ptf.FirstOrDefault(p => p.When.Hour == norm.Hour);
        
        if (ptfByHour is not null) return ptfByHour.PtfTlPerMwh;

        throw new InvalidOperationException($"PTF bulunamadı: {norm}");
    }
    
    private (decimal energy, decimal totalMwh) ComputeBaseEnergyAndTotalMwh(Meter meter, List<Consumption> list)
    {
        decimal sumEnergy = 0m;
        decimal totalMwh  = 0m;

        foreach (var c in list)
        {
            if (c.When == default)
                throw new InvalidOperationException($"Sayaç {meter.MeterNo}: tüketim kaydında tarih yok");

            var ptfVal = ResolvePtfValue(c.When);
            var unitEnergy = ptfVal + _priceBook.YekTlPerMWh;

            sumEnergy += unitEnergy * c.Mwh;
            totalMwh  += c.Mwh;
        }

        return (Round2(sumEnergy), Round3(totalMwh));
    }
    
    
    private static decimal Round2(decimal number) => Math.Round(number, 2, MidpointRounding.AwayFromZero);
    private static decimal Round3(decimal number) => Math.Round(number, 3, MidpointRounding.AwayFromZero);
}