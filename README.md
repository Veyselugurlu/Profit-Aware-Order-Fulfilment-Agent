# Profit-Aware Order Fulfilment Agent (Unity 6.3)

BLM5026 Bilgisayar Oyunlarında Yapay Zeka · Dönem projesi (Proje 2) · Veysel Uğurlu
Bursa Teknik Üniversitesi, Bilgisayar Mühendisliği Yüksek Lisans · Doç. Dr. İzzet Fatih Şentürk

Aynı ürün birden fazla depoda bulunabiliyor. Her sipariş geldiğinde ajan, siparişi hangi depodan göndereceğine ya da bölüp bölmeyeceğine karar veriyor. Bunu yaparken kargo maliyetini, gecikmeyi, bölünmüş gönderiyi ve stok tükenmesini dengeliyor. Simülasyon gerçek zamanlı bir Unity sahnesinde çalışıyor; aynı kod deneylerde de kullanılıyor.

- **Baseline:** en yakın depo, en düşük kargo maliyeti
- **Zorunlu AI 1:** açıklanabilir Utility AI: her aday plan 5 kritere göre (maliyet, süre, stok sağlığı, split, doluluk) puanlanır, ağırlıklı toplamı en yüksek plan seçilir; her kararın puan dökümü arayüzde
- **Zorunlu AI 2:** Utility AI'ın ağırlıklarını zaman içinde uyarlayan contextual bandit: LinUCB (unutma faktörlü) ve ikinci varyant olarak Thompson Sampling; her siparişte bir ağırlık profili seçer, teslimden sonra gerçek sonuçtan öğrenir

![Demo](docs/images/demo.gif)

![Simülasyon ekranı](docs/images/s08_linucb_high.png)

*High yük, dalgalı talep, LinUCB, 8x hız. Solda senaryo paneli ve depoların stok kartları; ortada harita (halkalar stok durumu, çubuklar paketleme kuyruğu, turkuaz/sarı kareler standart/ekspres paketler); sağda son kararın açıklaması: LinUCB'nin her ağırlık profili için skoru ve tahmini, gördüğü bağlam ve öğrenme durumu, altında seçilen profille Utility AI'ın her aday plan için kriter katkıları ve toplam puanı.*

## Durum

| Sprint | Tarih | Konu | Durum |
|---|---|---|---|
| S1 | 25–27 Eki | Kurulum, domain modeli, sipariş üretici, veri profili | tamamlandı |
| S2 | 28–30 Eki | Simülasyon motoru, stok, maliyet modeli, baseline'lar | tamamlandı |
| S3 | 31 Eki–2 Kas | Harita, A* yol ağı, canlı görselleştirme | tamamlandı |
| S4 | 3–5 Kas | Utility AI ve arayüz panelleri | tamamlandı |
| S5 | 6–8 Kas | Deney altyapısı, ön sonuçlar, Paper Draft I | tamamlandı |
| S6 | 2 Ara | Zorunlu AI 2: LinUCB ve Thompson Sampling contextual bandit, eğitim ve karar paneli | tamamlandı |
| S7 | 3 Ara | Final deneyleri: 30 test seed'inde karşılaştırma ve ablation, stres testleri, görülmemiş talep karışımı; unutma faktörü | tamamlandı |
| S8 | 3 Ara | Teslim hazırlığı: arayüz düzeltmeleri, FPS ölçümü, README (Game AI Connection), v1.0 Windows sürümü | tamamlandı |

Her sprint ayrı bir `feature/sNN-...` dalında geliştirilir ve bitince `main` dalına `--no-ff` ile birleştirilir. Final yönü föye göre belirlendi; ders konularına göre yapılan ilk vize sonrası çalışma (Perceptron/YSA) geri alındı (commit `b45a6d7`).

## Gereksinimler

- Unity 6000.3.x (6.3 LTS), Universal 2D, Input System
- Python 3.11 (veri hazırlama ve grafikler): `pip install -r tools/requirements.txt`

## Kurulum ve çalıştırma

1. Unity Hub → Add project from disk → bu klasör.
2. `Assets/_Game/Scenes/Main.unity` → **Play**.
3. Sahne kod ile kurulur: menü **Fulfilment → Build Main Scene**. Windows build: **Fulfilment → Build Windows Player** (çıktı `Builds/ProfitFulfilmentAgent/`).

```bash
Unity -batchmode -projectPath . -executeMethod Fulfilment.Editor.SceneBuilder.BuildSceneAndPlayerBatch -logFile build.log
```

### Kontroller

| Girdi | İşlev |
|---|---|
| Başlat / Duraklat, `Space` | simülasyonu başlatır veya duraklatır |
| Adım, `N` | bir simülasyon dakikası ilerletir |
| Sıfırla, `R` | episode'u aynı seed ile baştan kurar |
| 1x 2x 4x 8x, `1`–`4` | hız (1x'te bir saniye = 12 simülasyon dakikası) |
| Sol tık | depo, bölge veya paketi seçer; bilgileri sağ panelde |
| Sağ/orta tuşla sürükleme, `WASD` | haritayı kaydırır |
| Fare tekerleği, `F` | yakınlaştırır; `F` haritayı ekrana sığdırır |
| `Esc` | seçimi kaldırır |

### Paneller

- **Sol:** senaryo paneli (yük, rejim, politika, seed, stok seviyesi, split cezası; *Uygula* episode'u yeniden kurar, kod değişikliği gerekmez) ve her depo için stok kartı (stok sağlığı, tükenen ürünler, kuyruk, en kritik ürünler).
- **Sağ:** karar açıklaması. Seçim yokken son kararı, pakete veya bölgeye tıklanınca o siparişin kararını, depoya tıklanınca depo bilgisini gösterir.
- **Alt:** 8 canlı KPI ve saatlik servis seviyesi / stok bitmesi trendi.
- **Episode sonu özeti:** çalışan politikanın KPI'ları, diğer politikaların aynı seed ve aynı siparişlerle ekransız sonuçlarıyla yan yana; satır başına en iyi değer işaretli; "X ile oynat" aynı episode'u başka politikayla baştan oynatır. Üst çubuktaki *Sona atla* episode'u hemen bitirir.

### Komut satırı (build)

```bash
Builds/ProfitFulfilmentAgent/ProfitFulfilmentAgent.exe -scenario high -regime volatile -policy Utility -seed 3 -speed 4 -autoplay
```

Ek parametreler: `-select FC-D` (açılışta seç), `-skipToEndAt 10` (sona atla, özet ekranı), `-screenshot dosya.png -screenshotAt 15`, `-fpsLog fps.txt -quitAfter 30`, `-recordFrames klasör` (demo kareleri), `-batchmode -nographics -experiment ad` (ekransız deney).

### Performans

1280×720 ve 1920×1080'de, High senaryo, dalgalı talep, LinUCB, 8x hızda ortalama 143 FPS; ölçülen en uzun kare 28–83 ms (NVIDIA RTX 3050 Ti Laptop; `-fpsLog`, 55 saniye). Episode sonu özetindeki diğer politikalar arka planda hesaplandığı için bitişte ekran donmaz.

## Testler

122 EditMode testi: simülasyonun deterministik olması (aynı seed → aynı sipariş akışı), ayarların föydeki minimumları karşılaması, maliyet ve aday planlar, A*, Utility AI, genetik algoritma, bandit kol modeli (Sherman–Morrison güncellemesinin doğrudan ters matrisle aynı olması, unutma faktörü), gecikmeli ödül, deney koşucusunun paralel ve sıralı çalışmada aynı sonucu vermesi.

```bash
Unity -batchmode -projectPath . -runTests -testPlatform EditMode -testResults results/tests.xml
```

Unity Editor'da: Window → General → Test Runner → EditMode → Run All.

## Ayarlar

Bütün parametreler `Assets/StreamingAssets/configs/` altında JSON dosyalarıdır; kod değiştirmeden ayarlanır.

| Dosya | İçerik |
|---|---|
| `world.json` | 64×40 kurgusal şehir, 4 depo, 12 müşteri bölgesi, 30 ürün |
| `demand_profile.json` | saatlik talep, sepet büyüklüğü, adet, ürün popülerliği (veri setinden) |
| `scenarios/low.json`, `medium.json`, `high.json` | yük seviyeleri: 3 günde yaklaşık 630 / 1020 / 1620 sipariş, teslim sözü, stok günü, yenileme |
| `cost.json` | kargo, split cezası, gecikme, kayıp satış ve fırsat maliyeti katsayıları; hız ve işlem süresi |
| `regimes/stable.json`, `seasonal.json`, `volatile.json` | talep rejimleri: sabit, mevsimsel dalga, rastgele talep şokları |
| `policies/utility_default.json` | Utility AI kriterleri, tepki eğrileri ve ağırlıkları |
| `policies/weight_profiles.json` | uyarlayan politikaların seçtiği dört ağırlık profili |
| `policies/evolved_dna.json` | genetik algoritmanın doğrulama seed'lerinde seçtiği karar tablosu |
| `policies/linucb.json`, `policies/thompson.json` | eğitilmiş bandit kol modelleri ve ayarları (keşif, unutma faktörü) |
| `experiments/*.json` | deney tanımları: politikalar, yükler, rejimler, seed seti, stres ayarları |

## Veri seti

Talep deseni **UCI Online Retail II** veri setinden çıkarılır (Chen, 2012, [doi:10.24432/C5CG6D](https://doi.org/10.24432/C5CG6D), CC BY 4.0). Veriden yalnızca sipariş deseni alınır: saatlik dağılım, 1–5 ürünlük siparişlerin sepet büyüklüğü, satır başına adet ve en çok satan 30 ürünün sıralama-sıklık eğrisi. Depo ağı ve ürün kataloğu kurgusaldır. Ham veri repoya eklenmez; script onu indirilen zip dosyasından okur.

```bash
mkdir -p data/raw
curl -L -o data/raw/online_retail_ii.zip "https://archive.ics.uci.edu/static/public/502/online+retail+ii.zip"
python tools/prepare_retail_data.py data/raw/online_retail_ii.zip Assets/StreamingAssets/configs/demand_profile.json docs/data/retail_profile_stats.json
```

Temizleme adımları ve özet istatistikler `docs/data/retail_profile_stats.json` dosyasındadır.

## Hızlı kontrol

Unity menüsü **Fulfilment → Run Headless Check**: iki baseline × 3 yük × 3 rejim, tek seed. KPI tablosu Console'a, CSV'ler `results/_scratch/` altına yazılır.

```bash
Unity -batchmode -projectPath . -executeMethod Fulfilment.Editor.HeadlessRun.RunBatch -seed 1 -logFile log.txt
```

## Ön sonuçlar (Paper Draft I)

`vize_prelim` deneyi: Nearest, LowestCost, Utility ve Evolved × 3 yük × 3 rejim × 10 test seed (1001–1010), 360 episode. Her seed'de dört politika aynı sipariş akışıyla koşturulur; farklar aynı seed ve rejim üzerinden eşleşik olarak hesaplanır (n = 30). Ham veri `results/vize_prelim/runs.csv`, hangi kod ve ayarlarla üretildiği `meta.json` içindedir.

| Yük | Politika | Kâr (bin TL) | Servis (%) | Gecikme (%) | Split (%) | Stock-out (%) |
|---|---|---|---|---|---|---|
| Low | Nearest | 574,3 ± 48,2 | 85,9 ± 5,5 | 0,05 ± 0,27 | 7,27 ± 1,50 | 8,18 ± 4,40 |
| Low | LowestCost | 575,6 ± 48,0 | 85,9 ± 5,5 | 0,06 ± 0,29 | 6,07 ± 1,33 | 8,16 ± 4,38 |
| Low | Utility | 577,6 ± 48,7 | 86,2 ± 5,5 | 0,05 ± 0,29 | 5,54 ± 1,01 | 8,07 ± 4,40 |
| Low | Evolved | 577,2 ± 48,1 | 86,2 ± 5,5 | 0,05 ± 0,29 | 5,49 ± 1,28 | 8,07 ± 4,38 |
| Medium | Nearest | 943,3 ± 76,6 | 88,3 ± 5,9 | 0,51 ± 0,69 | 4,75 ± 1,47 | 6,82 ± 4,60 |
| Medium | LowestCost | 944,4 ± 76,7 | 88,4 ± 5,9 | 0,46 ± 0,67 | 3,69 ± 0,93 | 6,82 ± 4,61 |
| Medium | Utility | 948,2 ± 77,6 | 88,6 ± 5,9 | 0,45 ± 0,69 | 3,53 ± 0,91 | 6,69 ± 4,68 |
| Medium | Evolved | 949,0 ± 77,1 | 88,8 ± 5,8 | 0,44 ± 0,65 | 3,26 ± 0,98 | 6,62 ± 4,65 |
| High | Nearest | 1.507,2 ± 123,1 | 84,3 ± 5,9 | 6,26 ± 2,37 | 3,46 ± 1,22 | 6,73 ± 4,98 |
| High | LowestCost | 1.509,7 ± 122,7 | 84,4 ± 5,8 | 6,02 ± 2,03 | 2,52 ± 1,01 | 6,72 ± 4,97 |
| High | Utility | 1.521,0 ± 122,9 | 87,1 ± 6,2 | 3,31 ± 2,30 | 2,23 ± 0,84 | 6,46 ± 5,00 |
| High | Evolved | 1.522,5 ± 122,5 | 87,6 ± 6,2 | 2,82 ± 2,31 | 1,88 ± 0,75 | 6,40 ± 5,02 |

*Ortalama ± standart sapma, hücre başına 30 episode (10 seed × 3 rejim). Seed'ler arası fark büyük olduğu için politikalar eşleşik farklarla karşılaştırılır:* Utility − LowestCost kâr farkı Low'da +2.010 TL (%95 GA [+588, +3.432], p = 0,007), Medium'da +3.782 TL ([+1.649, +5.916], p = 0,001), High'da +11.263 TL ([+5.875, +16.652], p = 0,0002). High yükte Utility gecikme oranını 2,7 puan (yaklaşık %45) düşürür ve servis seviyesini 2,7 puan artırır (p < 0,0001, 30 eşleşmenin 30'unda). GA ile evrimleşen karar tablosu (Evolved), sabit ağırlıklı Utility'ye göre kârda anlamlı fark göstermez; High yükte gecikmeyi 0,49 puan daha düşürür (%3,31 → %2,82, p < 0,001, 30 eşleşmenin 28'inde) ve servis seviyesini 0,47 puan artırır (p < 0,001).

![Kâr farkı](results/vize_prelim/figures/profit_difference.png)
![Gecikme oranı](results/vize_prelim/figures/late_rate.png)

## Genetik algoritma ile evrimleşen karar tablosu (Hafta 7)

Dersin "Stay on Platform" uygulamasındaki `DNA` / `Brain` / `PopulationManager` yapısı sipariş ajanına uyarlanmıştır. Botun "önümde zemin var mı?" sensörünün yerini üç ikili sensör alır (sipariş ekspres mi, en yakın depoda stok riski var mı, en yakın deponun kuyruğu 30 dakikayı geçti mi). 8 durumun her biri için bir gen, siparişin hangi Utility ağırlık profiliyle (dengeli, maliyet öncelikli, hız öncelikli, stok koruyucu) karar verileceğini seçer. Operatörler dersteki gibidir: tek noktalı çaprazlama, gen başına farklı değere mutasyon, en iyi 2 bireyin korunması, üst yarıdan ebeveyn seçimi, 24 bireylik sabit nüfus. Fitness, 4 eğitim episode'unda sipariş başına kârdır.

Dersin sınıf deneyi tekrarlanmıştır: %0 / %10 / %30 mutasyon × 3 GA seed (2026–2028), 20 nesil. %0 mutasyonda çeşitlilik 5–7 nesilde tek genoma çöker ve en iyi fitness daha düşükte kalır; %10 en iyi sonuca ulaşır; %30 çeşitliliği korur ama ortalama fitness'i düşürür. Doğrulama seed'lerinde (501–510) en iyi çıkan genom `[0, 0, 0, 3, 2, 0, 3, 2]`'dir: ekspres siparişte hız öncelikli, stok riskinde stok koruyucu profil.

![Evrim](results/evolve_profiles/figures/evolution.png)

```bash
Unity -batchmode -projectPath . -executeMethod Fulfilment.Editor.ExperimentCli.Evolve -experiment evolve_profiles -logFile evolve.log
python tools/analyze_evolution.py results/evolve_profiles
```

### Dersin script'leri birebir: Stay on Platform

Dersin dört script'i (`DNA`, `Brain`, `PopulationManager`, `DeathZone`) `Assets/_Game/Week3Lab/Scripts/` altında değiştirilmeden durur; yalnızca TODO A–D sunudaki çözümlerle doldurulmuştur (git geçmişinde ayrı commit). `Assets/_Game/Week3Lab/Week3_StayOnPlatform.unity` sahnesi Play ile çalışır; build'de `-week3lab` ile açılır. Sınıf deneyi (%0 / %10 / %30 mutasyon × seed 2026–2028, 24 birey, 8 sn deneme, 30 nesil) script'lere dokunmadan, `PopulationManager`'ın nesil log'u okunarak koşturulur:

| Mutasyon | 1. nesil ortalama | 30. nesil ortalama | 30. nesil en iyi | Hayatta kalan (24) |
|---|---|---|---|---|
| %0 | 8,75 | 15,62 | 16,02 | 24,0 |
| %10 | 8,75 | 14,37 | 16,09 | 22,3 |
| %30 | 8,75 | 12,19 | 16,06 | 21,0 |

İki genli tabloda yalnızca 9 strateji olduğu için iyi çözüm ("zeminde ileri, kenarda dön") ilk nesillerde bulunur; mutasyon burada yalnızca ortalamayı düşürür. Sipariş ajanındaki 65.536 stratejilik tabloda ise %0 mutasyon erken kilitlenir; mutasyonun değeri arama uzayının büyüklüğüne bağlıdır.

![Week 3 lab](results/week3lab/figures/week3lab.png)

```bash
bash tools/run_week3lab.sh results/week3lab
python tools/analyze_week3lab.py results/week3lab
```

Föye göre genetik algoritma tek başına zorunlu Game AI çekirdeği sayılmaz; burada karşılaştırma yöntemi olarak raporlanır. Zorunlu uyarlayan ajan aşağıdaki contextual bandit bölümündedir.

## Uyarlayan ajan: contextual bandit (Zorunlu AI 2)

Föyün Proje 2 için istediği ikinci zorunlu bileşen: Utility AI'ın ağırlıklarını zaman içinde uyarlayan bir Contextual Bandit. İki sürüm var, ikisi de `Assets/_Game/Scripts/AI/Bandit/` altında:

- `LinUCB` (Li vd., 2010): her ağırlık profili (dengeli, maliyet öncelikli, hız öncelikli, stok koruyucu; Evolved'ın da kullandığı profiller) bir koldur. Her kol, siparişin bağlamından beklenen ödülü bir ridge regresyonla tahmin eder; seçim tahmin + α·belirsizlik ile yapılır. Belirsizlik, o bağlama benzer durumlar gözlendikçe küçülür.
- `Thompson` (doğrusal Thompson Sampling, Agrawal ve Goyal, 2013): aynı model; kol, tahminin belirsizliğine göre rastgele çekilen katsayılarla seçilir. Ablation için ikinci varyant.

Bağlam (föyün istediği state): ekspres mi, en yakın depodaki stok örtüsü ve siparişi tek başına karşılayıp karşılayamadığı, en yakın depo ve ağ genelindeki kuyruk, son bir saatteki sipariş hızı, en ucuz kargo ve adaylar arası kargo farkı, en geniş süre payı, split gerekip gerekmediği, adet (11 değer + sabit). Kararı seçilen profille Utility AI verir; karar panelinde her profilin skoru, tahmini, bağlam ve öğrenme durumu görünür. Siparişin son paketi teslim edilince ödül gelir (1 − kayıp / 600 TL; kayıp = tam marj − gerçekleşen kâr, istenirse fırsat maliyeti de) ve kol modeli Sherman–Morrison formülüyle güncellenir. Seçilen profille aynı planı seçecek profiller aynı sonucu alacağı için onların modeli de aynı ödülle güncellenir; siparişlerin yaklaşık %22'sinde profiller farklı plan seçer.

Eğitim (`train_linucb`, `train_thompson`): her aday (keşif gücü ve kol modellerinin unutma faktörü γ; ödülde fırsat maliyeti yok, ilk eğitimde doğrulamada daha iyi çıktığı için) 360 eğitim episode'unu (seed 1–40 × 3 yük × 3 rejim) oynar; adaylar doğrulama seed'lerinde (501–510, 90 episode, öğrenmeye devam ederek) karşılaştırılır, en iyisi `policies/linucb.json` / `policies/thompson.json`'a yazılır. Test seed'leri kullanılmaz. Seçilen: LinUCB α 0,1 ve γ 0,999 (doğrulama 901,34 TL/sipariş), Thompson v 0,25 ve γ 0,9999 (901,07); sabit Utility 901,66. Unutma faktörünün neden eklendiği ve test sonuçları aşağıdaki final deneyleri bölümünde.

![Bandit training](results/bandit_training/figures/bandit_training.png)

```bash
Unity -batchmode -nographics -projectPath . -executeMethod Fulfilment.Editor.ExperimentCli.TrainBandit -experiment train_linucb -logFile linucb.log
Unity -batchmode -nographics -projectPath . -executeMethod Fulfilment.Editor.ExperimentCli.TrainBandit -experiment train_thompson -logFile thompson.log
python tools/analyze_bandit_training.py results/train_linucb results/train_thompson --out results/bandit_training
```

## Final deneyleri (30 test seed'i)

Föyün zorunlu deney zinciri (basit kural → sabit Utility → uyarlayan politika), ablation, stres testleri ve görülmemiş talep karışımı. Bütün deneyler test seed'leri 1001–1030 üzerinde, her yük seviyesinde 90 eşleşik episode ile koşar (3 rejim × 30 seed; talep oynaklığı rejimlerle her deneyde vardır). p değerleri her karşılaştırma ailesinde Holm ile düzeltilir.

| Deney | İçerik |
|---|---|
| `final_main` | Nearest, LowestCost, Utility, Evolved, LinUCB, Thompson ve iki ablation varyantı: `LinUCB-Frozen` (uyarlama kapalı: test sırasında öğrenmez), `LinUCB-Scratch` (ön eğitim yok) |
| `stress_stock80`, `stress_stock60` | Stok seviyesi %80 ve %60 |
| `stress_split80`, `stress_split160` | Split cezası 80 ve 160 TL |
| `unseen_mix` | Eğitimde görülmemiş talep: %40 ekspres, nehrin doğusundaki 7 bölgede 1,8 kat talep |

### İlk sürüm, bulunan sorun ve düzeltme

İlk LinUCB (unutmasız) test seed'lerinde sabit Utility'den daha kötüydü (High yükte gecikme +0,35 puan, Holm sonrası anlamlı) ve uyarlama açık/kapalı varyantları arasında hiçbir koşulda fark yoktu. Nedeni: ön eğitimde her kol yaklaşık 380 bin sipariş gördüğü için model, bir episode içindeki yaklaşık 1.500 yeni gözlemle neredeyse hiç değişmiyordu. Düzeltme olarak kol modellerine bir unutma faktörü γ eklendi (discounted LinUCB, Russac vd., 2019): her güncellemeden önce A ← γA + (1 − γ)λI, b ← γb; hafıza yaklaşık 1 / (1 − γ) gözlem. γ ∈ {1; 0,9999; 0,999; 0,99} yalnızca doğrulama seed'lerinde seçildi (LinUCB γ = 0,999; Thompson γ = 0,9999). Test sonuçları görüldükten sonra yapılan bu değişiklik makalede açıkça yazılır; ilk sürümün sonuçları git geçmişinde (commit 86f4049) durur.

### Sonuçlar (düzeltilmiş sürüm, High yük, aynı seed ve rejim, n = 90)

| Politika | Kâr (bin TL) | Gecikme (%) | Servis (%) |
|---|---|---|---|
| LowestCost | 1.485,8 | 5,30 | 84,3 |
| Utility | 1.492,9 | 2,98 | 86,4 |
| Evolved | 1.493,0 | 2,61 | 86,7 |
| LinUCB | 1.493,4 | 2,32 | 87,1 |
| Thompson | 1.492,6 | 2,84 | 86,6 |

- LinUCB − Utility: gecikme −0,65 puan, servis +0,63 puan (ikisi de Holm p < 0,001; 90 episode'un 78'inde daha az geç), kâr +542 TL (anlamlı değil).
- LinUCB − LowestCost: kâr +7.639 TL, gecikme −2,98 puan (ikisi de anlamlı).
- Stres testlerinde LinUCB, High yükte gecikmeyi altı koşulun beşinde Utility'ye göre anlamlı biçimde azaltır; en büyük fark görülmemiş talepte (−1,44 puan). Zayıf nokta Medium yük: kâr Utility'nin yaklaşık 1.100–1.400 TL altında (varsayılan ve split koşullarında Holm sonrası anlamlı). 162 hücrenin 14'ünde LinUCB, Utility'den anlamlı biçimde kötüdür (`results/final/failure_cases.csv`).
- Ablation: uyarlama açık ile kapalı (LinUCB-Frozen) arasında fark yok; iyileşmenin kaynağı test sırasındaki uyarlama değil, eğitimdeki unutmanın son siparişlere göre şekillendirdiği karar kuralıdır. Ön eğitimsiz LinUCB High yükte 0,91 puan daha fazla geç kalır (Holm p < 0,001).

![Final vs Utility](results/final/figures/final_vs_utility.png)

![Stress tests](results/final/figures/final_stress.png)

```bash
for e in final_main stress_stock80 stress_stock60 stress_split80 stress_split160 unseen_mix; do
  Unity -batchmode -nographics -projectPath . -executeMethod Fulfilment.Editor.ExperimentCli.Run -experiment $e -logFile $e.log
done
python tools/analyze_final.py results --out results/final
```

## Deneyleri tekrar üretme

Deneyler `Assets/StreamingAssets/configs/experiments/*.json` dosyalarıyla tanımlanır. Seed setleri kodda tek yerde tanımlıdır (`SeedSets`): eğitim 1–40, doğrulama 501–510, test 1001–1010, uyarlayan politikaların final testi 1001–1030. Raporlanan sonuçlar yalnızca test seed'lerinden gelir; ayarlama, eğitim ve kalibrasyon eğitim ve doğrulama seed'leriyle yapılır. Her koşunun `meta.json` dosyasında git commit'i, commit'lenmemiş kod değişikliği olup olmadığı, ayar dosyalarının SHA-256 özeti ve Unity sürümü bulunur.

Final sonuçlarının tamamı sırayla şöyle yeniden üretilir (toplam yaklaşık 1 saat):

1. `train_linucb` ve `train_thompson` (bandit eğitimi, `ExperimentCli.TrainBandit`) → `python tools/analyze_bandit_training.py`
2. `final_main`, `stress_stock80`, `stress_stock60`, `stress_split80`, `stress_split160`, `unseen_mix` (`ExperimentCli.Run`) → `python tools/analyze_final.py results --out results/final`

```bash
# 1) Deneyi koştur (Unity Editor, ekransız) -> results/vize_prelim/runs.csv + meta.json
Unity -batchmode -projectPath . -executeMethod Fulfilment.Editor.ExperimentCli.Run -experiment vize_prelim -logFile exp.log
# veya build ile (aynı sonuç)
Builds/ProfitFulfilmentAgent/ProfitFulfilmentAgent.exe -batchmode -nographics -experiment vize_prelim -out results/vize_prelim

# 2) Tablolar, eşleşik karşılaştırmalar ve figürler
python tools/analyze.py results/vize_prelim
```

`analyze.py` çıktıları: `summary.csv` (politika × yük × rejim için ortalama, std, %95 GA), `comparisons.csv` (Utility'nin her politikaya karşı eşleşik farkı, t-testi, Wilcoxon, Cohen's d; `better_policy` ve `significant_95` sütunları farkın yönünü ve anlamlılığını açıkça yazar), `table_main.csv/.tex`, `figures/*.png|pdf`. Editör ve build aynı deneyde birebir aynı `runs.csv`'yi üretir (çalışma süresi sütunu hariç).

## Proje yapısı

```
Assets/_Game/Scripts/Simulation/    saf C#: dünya, stok, sipariş üretici, rastgele sayı akışları (UnityEngine yok)
Assets/_Game/Scripts/AI/            saf C#: politikalar (baseline, Utility AI, Evolved, Bandit/ LinUCB ve Thompson)
Assets/_Game/Week3Lab/              dersin genetik algoritma script'leri, değiştirilmeden (sınıf deneyi)
Assets/_Game/Scripts/Experiments/   saf C#: deney koşucu
Assets/_Game/Scripts/Presentation/  Unity: sahne, arayüz, ayar yükleyici
Assets/_Game/Tests/EditMode/        birim testleri
Assets/StreamingAssets/configs/     JSON ayarlar
tools/                              veri hazırlama ve analiz scriptleri (Python)
docs/                               veri istatistikleri, görseller
```

AI, simülasyon ve arayüz katmanları ayrı assembly'lerdir. Simülasyon ve AI katmanı UnityEngine'e bağlı değildir; böylece canlı demo ile deney koşusu aynı kodu kullanır.

## Game AI Connection

Bu projede kullanılan yöntemler oyun yapay zekâsından gelir; burada bir oyun karakterinin kararı yerine bir e-ticaret deposunun gönderim kararını verirler.

| Oyun yapay zekâsındaki rolü | Bu projedeki rolü |
|---|---|
| **Utility AI** (zorunlu AI 1). Oyunlarda bir karakter, olası eylemlerin her birini birkaç ölçüte göre puanlar ve en yüksek puanlıyı seçer (ör. açlık, tehlike, mesafe; The Sims'teki ihtiyaç puanları, Dave Mark'ın utility tabanlı karar sistemi). Tepki eğrileri, bir ölçütün ne zaman önem kazandığını belirler. | Her sipariş için aday gönderim planları beş ölçüte göre (maliyet, süre payı, stok sağlığı, split, doluluk) puanlanır ve en yüksek puanlı plan seçilir. Tepki eğrileri örneğin süre payı 30 dakikanın altına inince planı sert cezalandırır. Karar panelinde her ölçütün katkısı, oyunlardaki "karakter neden bunu yaptı" hata ayıklama ekranları gibi gösterilir. |
| **Contextual bandit** (zorunlu AI 2). Oyunlarda oyuncuya veya duruma göre davranış ya da zorluk seçmek için kullanılır: o anki bağlama bakılır, seçeneklerden biri denenir, sonuçtan öğrenilir; az denenmiş seçeneklere de şans tanınır. | Her siparişte bağlam (stok, talep hızı, kargo maliyeti, gecikme payı, kuyruk, split ihtiyacı) okunur ve Utility AI'ın dört ağırlık profilinden biri seçilir. Böylece oyunlardaki "duruma göre farklı davranan karakter" gibi, ajan yoğun ve sakin dönemlerde farklı öncelikle karar verir. LinUCB belirsizlik payıyla, Thompson Sampling rastgele örneklemeyle keşif yapar; unutma faktörü değişen talebe uyum sağlar. |
| **A\*** (yardımcı modül). Oyunlarda karakterlerin haritada yol bulması. | Depo ile bölge arasındaki gerçek yol mesafesi; nehir ve üç köprü yüzünden kuş uçuşu yakın bir depo yol olarak uzak olabilir. Kargo maliyeti ve teslim süresi bu yoldan hesaplanır. Föye göre A\* tek başına zorunlu AI sayılmaz. |
| **Genetik algoritma** (karşılaştırma yöntemi). Derste platformdan düşmemeyi öğrenen karakterlerin davranışının evrimi. | Evolved politikası: sensör → ağırlık profili tablosu eğitim episode'larında evrimleştirilir. Föye göre genetik algoritma tek başına zorunlu AI sayılmaz; uyarlayan ajanın karşılaştırıldığı güçlü bir politika olarak kullanılır. |
| **Oyun döngüsü**: algıla → karar ver → eylem yap → dünyadan geri bildirim al. | Her simülasyon dakikası bir oyun karesi gibidir: siparişler gelir (algı), politika plan seçer (karar), stok düşer ve paketler yola çıkar (eylem), teslimatla kâr ve gecikme gelir (geri bildirim). Canlı demo ile ekransız deneyler aynı kodu çalıştırır. |

Endüstriyel karşılığı: çok depolu e-ticarette sipariş karşılama kararı, depo ve kargo maliyetini, gecikmeyi ve stoğun gelecekteki siparişler için korunmasını aynı anda dengelemek zorundadır. Oyun yapay zekâsının iki özelliği burada doğrudan işe yarar: kararların hızlı ve açıklanabilir olması (Utility AI'ın puan dökümü) ve davranışın ortama göre uyarlanması (bandit).

## Lisanslar

| Kaynak | Lisans |
|---|---|
| UCI Online Retail II veri seti | CC BY 4.0 |
| Kod | ders projesi, tüm hakları saklıdır |
| İkonlar ve harita zemini | harici asset yok; `SpriteFactory` ile kod içinde çizilir |

## Yapay zekâ kullanımı

Ders politikası gereği belirtilir: çalışmanın hazırlanmasında yapay zekâ destekli araçlardan yararlanılmıştır.
