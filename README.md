# SayaxTaskApi

### Elektrik satış senaryosu için müşteri faturası ve belediye BTV toplamı hesaplayan Web API.

- Platform: .NET 8, Minimal API
- IDE: Rider (macOS)
- Veri kaynağı (proje kökü): Excel (Sayax_Task_Veri.xlsx)

## 1) Başlangıç

```
dotnet add package ClosedXML
```

```
dotnet run
```

## 2) Endpoint’ler

### GET /api/invoices

#### Tüm sayaçlar için faturaları döner.

Sorgu parametreleri:

- path (opsiyonel): Excel tam yolu
- month (opsiyonel, ileride eklenebilir): YYYY-MM formatı (örn. 2024-07)

Örnek:

``` c#
GET http://localhost:5133/api/invoices
```

\
Örnek çıktı (kısaltılmış):

```json
[
  {
    "meterNo": "S1",
    "municipality": "Kadıköy",
    "totalConsumptionMwh": 1867.84,
    "energy": 3758032.12,
    "comission": 187901.61,
    "distribution": 933920,
    "btv": 37580.32,
    "kdv": 491743.41,
    "grandTotal": 5409177.46
  }
]
```
<br>

### GET /api/municipalities

#### Belediye bazında BTV toplamlarını döner.

``` json
[
  { "municipality": "Kadıköy", "totalBtv": 82543.44 },
  { "municipality": "Maltepe", "totalBtv": 63950.58 }
]
```

## 3) Excel Beklentisi

### Sayfa: Sayac Bilgileri

| Kolon | Açıklama                                                                          |
|-------|-----------------------------------------------------------------------------------|
| A     | Sayaç No (örn. S1)                                                                |
| B     | Satış Yöntemi (örn. PTF+YEK %Komisyon, PTF+YEK + Komisyon(TL), Tarife - %İndirim) |
| C     | Komisyon / İndirim (örn. %5, 5, 0.05, 20 TL, 20)                                  |
| D     | BTV Oranı (örn. 0.01)                                                             |
| E     | KDV Oranı (örn. 0.10)                                                             |
| F     | Tarife Adı (Sanayi / Ticarethane)                                                 |
| G     | Belediye (örn. Kadıköy)                                                           |
<br>

### Sayfalar: S1 Tuketim, S2 Tuketim, S3 Tuketim

| Kolon | Açıklama                       |
|-------|--------------------------------|
| A     | Sayaç No                       |
| B     | Tarih (gün)                    |
| C     | Saat (1..24 → 1 = 00:00-01:00) |
| D     | Tüketim (MWh)                  |
<br>

### Sayfa: Fiyat Bilgileri
- Saatlik PTF tablosu: (Tarih-Saat, PTF TL/MWh)
- Sabit birimler metin satırları olarak (ör. YEK 300 TL, Sanayi Enerji 2800 TL/MWh, Sanayi Dağıtım 500 TL/MWh, vb.)

Not: Saat Eşleştirme → Tam tarih-saat eşleşmesi bu senaryoda bulunamadığı için saat bazlı fallback (aynı Hour) devreye giriyor.

## 4) Hesap Kuralları (özet)
### S1: PTF + YEK ve %Komisyon
- Enerji: Σ (Saatlik MWh * (PTF_saat + YEK))
- Komisyon: Enerji * Komisyon(%)
- Dağıtım: Toplam MWh * Dağıtım Birim
- BTV: Enerji * BTV(%)
- KDV: (Enerji + Komisyon + Dağıtım + BTV) × KDV(%)
- Fatura: Enerji + Komisyon + Dağıtım + BTV + KDV

### S2: PTF + YEK ve Komisyon (TL/MWh)
- Enerji: Σ (Saatlik MWh × (PTF_saat + YEK))
- Komisyon: Toplam MWh × Komisyon(TL/MWh)
- Diğer kalemler S1 ile aynı.

### S3: Tarife − %İndirim
- Enerji: Toplam MWh * (Tarife Birim * (1 − İndirim%))
- Dağıtım/BTV/KDV/Fatura: S1 ile aynı (Komisyon = 0).

Birim standardı: MWh / TL

## 5) Mimari (kısa)
- ExcelLoader → Excel’i okur, sade modellere dönüştürür.
- BillingCalculator → Satış kurallarını uygular (3 satış yöntemi).
- Program.cs → Minimal API endpoint’leri.
- Yardımcı kontroller:
	- Tüketimde default tarih yakalanır.
	- PTF bulunamazsa açıklayıcı hata (ve saat fallback).
	- Toplu endpoint’te sayaç bazında try/catch.

## 6) Çalıştırma Örnekleri
``` c#
# tüm faturalar
curl "http://localhost:5133/api/invoices"


# belediye toplam BTV
curl "http://localhost:5133/api/municipalities"
```