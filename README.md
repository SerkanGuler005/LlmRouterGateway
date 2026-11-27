# LLM Router & Resilience Gateway (.NET 8)

Gelen istemlerin karmaşıklığını heuristik kurallarla analiz ederek uygun model katmanına yönlendiren, sağlayıcı hatalarında otomatik **fallback** ve **Circuit Breaker** mekanizması işleten Clean Architecture tabanlı .NET 8 ağ geçidi.

## Mimari ve Dizin Yapısı

```text
LlmRouterGateway/
├── src/
│   ├── LlmRouterGateway.Domain/          # Çekirdek modeller (ChatRequest, ModelProfile, CircuitStatus, ModelTier)
│   ├── LlmRouterGateway.Application/     # HeuristicComplexityAnalyzer, TieredRoutingPolicy, LlmRouterService
│   ├── LlmRouterGateway.Infrastructure/  # DefaultModelCatalog, InMemoryCircuitBreakerService, SimulatedModelProviderClient
│   └── LlmRouterGateway.Api/             # Minimal API uç noktaları ve DI yapılandırması
└── tests/
    └── LlmRouterGateway.Tests/           # Yönlendirme, normalizasyon ve devre kesici birim testleri
```

## Model Katmanları ve Yönlendirme Kuralları

`HeuristicComplexityAnalyzer`, gelen `prompt` ve `taskType` alanlarını analiz ederek **0–100** arasında bir karmaşıklık skoru hesaplar:

* **Metin Normalizasyonu ve Gürültü Filtreleme:** Türkçe karakter normalizasyonu yapar, ardışık tekrarlanan karakterleri ve anlamsız uzatmaları temizleyerek yapay skor şişmesini engeller.
* **Anahtar Kelime ve Yapı Puanlaması:** `özetle`, `nutuk`, `analiz`, `mimari`, `karşılaştır` gibi kapsam/muhakeme sinyalleri ile kod blokları ve uzun metinler skoru yukarı taşır.

| Model ID | Katman (`ModelTier`) | Sağlayıcı | Simüle Gecikme | Hedef Kullanım Senaryosu |
| :--- | :--- | :--- | :--- | :--- |
| `fast-mini` | `FastMini` (0) | `SimulatedGateway` | ~25–40 ms | Kısa sohbet, selamlama ve düşük karmaşıklıklı istemler |
| `balanced-pro` | `BalancedPro` (1) | `SimulatedGateway` | ~60–80 ms | Orta düzey özetleme, sınıflandırma ve genel görevler |
| `reasoning-max` | `ReasoningMax` (2) | `SimulatedGateway` | ~120–130 ms | Yüksek karmaşıklıklı analiz, kapsamlı özet ve fallback hedefi |

## Dayanıklılık (Resilience) Parametreleri

* **Otomatik Fallback:** Birincil model hata döndürdüğünde veya devresi açık (`Open`) olduğunda istek kesilmez; katalogdaki bir sonraki uygun modele devredilir ve tüm deneme geçmişi `attempts` dizisinde döner.
* **Circuit Breaker Yapılandırması (`InMemoryCircuitBreakerService`):**
  * **Hata Eşiği (`failureThreshold`):** `2` ardışık hata
  * **Açık Kalma Süresi (`openDuration`):** `20` saniye
  * **Durum Geçişleri:** `0` (`Closed`) $\rightarrow$ `1` (`Open`) $\rightarrow$ `2` (`HalfOpen`) $\rightarrow$ `0` (`Closed`)

## Kurulum ve Çalıştırma

### 1. API'yi Başlatma

```bash
cd C:\Projects\LlmRouterGateway
dotnet run --project src\LlmRouterGateway.Api\LlmRouterGateway.Api.csproj --urls http://localhost:5088
```

### 2. Testleri Çalıştırma

```bash
dotnet test
```

## API Kullanımı

### Tamamlama İsteği (`POST /v1/chat/completions`)

```json
{
  "tenantId": "tenant-1",
  "prompt": "nutuk u özetle"
}
```

**Örnek Yanıt (Fallback Senaryosu):**

```json
{
  "isSuccess": true,
  "content": "[reasoning-max / ReasoningMax] Kiraci=tenant-1 | Yanit: Kısa soru 1",
  "selectedModelId": "reasoning-max",
  "selectedTier": 2,
  "complexityScore": 10,
  "routingReason": "hedef katman FastMini (kısa prompt (skor: 10))",
  "attempts": [
    {
      "modelId": "fast-mini",
      "providerName": "SimulatedGateway",
      "succeeded": false,
      "skippedByCircuitBreaker": false,
      "latencyMs": 39,
      "errorCode": "503",
      "errorMessage": "Simüle edilen 503 hatasi (fast-mini)"
    },
    {
      "modelId": "reasoning-max",
      "providerName": "SimulatedGateway",
      "succeeded": true,
      "skippedByCircuitBreaker": false,
      "latencyMs": 127,
      "errorCode": null,
      "errorMessage": null
    }
  ],
  "errorCode": null,
  "errorMessage": null
}
```

### Devre Durumlarını İzleme (`GET /v1/circuits`)

Tüm modellerin anlık devre durumunu, ardışık hata sayısını ve `retryAfterUtc` zaman damgasını döndürür.

### Hata Simülasyonu (`POST /v1/admin/simulate-error`)

Belirli bir modelde çalışma zamanı hatası zorlamak için:

```json
{
  "modelId": "fast-mini",
  "errorCode": "503"
}
```

Zorlanan hatayı temizleyip modeli normale döndürmek için:

```json
{
  "modelId": "fast-mini",
  "errorCode": null
}
```