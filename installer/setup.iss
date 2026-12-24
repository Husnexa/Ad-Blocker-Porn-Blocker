; Built by scripts\build.ps1 -Setup
[Setup]
AppId={{6C0A1C1B-0F6B-4C0E-9B53-8E5C7D2A41F7}
AppName=Ad Blocker & Porn Blocker
AppVersion={#Version}
VersionInfoVersion={#Version}
AppPublisher=M. Husnan
AppPublisherURL=https://husnexa.pk
DefaultDirName={autopf}\Ad Blocker Porn Blocker
DisableWelcomePage=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DefaultGroupName=Ad Blocker & Porn Blocker
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
MinVersion=10.0.17763
OutputDir=..\release
OutputBaseFilename=Ad-Blocker-Porn-Blocker-Setup-{#Version}
SetupIconFile=..\src\AdBlocker\Assets\icon.ico
UninstallDisplayIcon={app}\AdBlocker.exe
WizardStyle=modern
WizardImageFile=pictures\side.bmp
WizardSmallImageFile=pictures\corner.bmp
Compression=lzma2
SolidCompression=yes
CloseApplications=no
; The language of Windows, or English.
ShowLanguageDialog=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ar"; MessagesFile: "compiler:Languages\Arabic.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "it"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "pl"; MessagesFile: "compiler:Languages\Polish.isl"
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "ja"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "ko"; MessagesFile: "compiler:Languages\Korean.isl"
Name: "th"; MessagesFile: "compiler:Languages\Thai.isl"
Name: "ta"; MessagesFile: "compiler:Languages\Tamil.isl"
Name: "he"; MessagesFile: "compiler:Languages\Hebrew.isl"
Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"
Name: "sv"; MessagesFile: "compiler:Languages\Swedish.isl"
Name: "nb"; MessagesFile: "compiler:Languages\Norwegian.isl"
Name: "da"; MessagesFile: "compiler:Languages\Danish.isl"
Name: "fi"; MessagesFile: "compiler:Languages\Finnish.isl"
Name: "cs"; MessagesFile: "compiler:Languages\Czech.isl"
Name: "sk"; MessagesFile: "compiler:Languages\Slovak.isl"
Name: "hu"; MessagesFile: "compiler:Languages\Hungarian.isl"
Name: "sl"; MessagesFile: "compiler:Languages\Slovenian.isl"
Name: "uk"; MessagesFile: "compiler:Languages\Ukrainian.isl"
Name: "bg"; MessagesFile: "compiler:Languages\Bulgarian.isl"
Name: "ca"; MessagesFile: "compiler:Languages\Catalan.isl"
Name: "ptPT"; MessagesFile: "compiler:Languages\Portuguese.isl"
Name: "hy"; MessagesFile: "compiler:Languages\Armenian.isl"
Name: "id"; MessagesFile: "compiler:Default.isl,languages\id.isl"
Name: "vi"; MessagesFile: "compiler:Default.isl,languages\vi.isl"
Name: "zh"; MessagesFile: "compiler:Default.isl,languages\zh.isl"
Name: "zhTW"; MessagesFile: "compiler:Default.isl,languages\zhTW.isl"
Name: "hi"; MessagesFile: "compiler:Default.isl,languages\hi.isl"
Name: "ur"; MessagesFile: "compiler:Default.isl,languages\ur.isl"
Name: "bn"; MessagesFile: "compiler:Default.isl,languages\bn.isl"
Name: "te"; MessagesFile: "compiler:Default.isl,languages\te.isl"
Name: "mr"; MessagesFile: "compiler:Default.isl,languages\mr.isl"
Name: "gu"; MessagesFile: "compiler:Default.isl,languages\gu.isl"
Name: "pa"; MessagesFile: "compiler:Default.isl,languages\pa.isl"
Name: "ml"; MessagesFile: "compiler:Default.isl,languages\ml.isl"
Name: "kn"; MessagesFile: "compiler:Default.isl,languages\kn.isl"
Name: "ne"; MessagesFile: "compiler:Default.isl,languages\ne.isl"
Name: "si"; MessagesFile: "compiler:Default.isl,languages\si.isl"
Name: "fa"; MessagesFile: "compiler:Default.isl,languages\fa.isl"
Name: "ps"; MessagesFile: "compiler:Default.isl,languages\ps.isl"
Name: "sd"; MessagesFile: "compiler:Default.isl,languages\sd.isl"
Name: "am"; MessagesFile: "compiler:Default.isl,languages\am.isl"
Name: "sw"; MessagesFile: "compiler:Default.isl,languages\sw.isl"
Name: "af"; MessagesFile: "compiler:Default.isl,languages\af.isl"
Name: "mk"; MessagesFile: "compiler:Default.isl,languages\mk.isl"
Name: "el"; MessagesFile: "compiler:Default.isl,languages\el.isl"
Name: "sq"; MessagesFile: "compiler:Default.isl,languages\sq.isl"
Name: "hr"; MessagesFile: "compiler:Default.isl,languages\hr.isl"
Name: "sr"; MessagesFile: "compiler:Default.isl,languages\sr.isl"
Name: "ro"; MessagesFile: "compiler:Default.isl,languages\ro.isl"
Name: "et"; MessagesFile: "compiler:Default.isl,languages\et.isl"
Name: "lv"; MessagesFile: "compiler:Default.isl,languages\lv.isl"
Name: "lt"; MessagesFile: "compiler:Default.isl,languages\lt.isl"
Name: "az"; MessagesFile: "compiler:Default.isl,languages\az.isl"
Name: "kk"; MessagesFile: "compiler:Default.isl,languages\kk.isl"
Name: "uz"; MessagesFile: "compiler:Default.isl,languages\uz.isl"
Name: "ka"; MessagesFile: "compiler:Default.isl,languages\ka.isl"
Name: "ms"; MessagesFile: "compiler:Default.isl,languages\ms.isl"
Name: "fil"; MessagesFile: "compiler:Default.isl,languages\fil.isl"
Name: "my"; MessagesFile: "compiler:Default.isl,languages\my.isl"
Name: "km"; MessagesFile: "compiler:Default.isl,languages\km.isl"
Name: "paPK"; MessagesFile: "compiler:Default.isl,languages\paPK.isl"
Name: "zhHK"; MessagesFile: "compiler:Default.isl,languages\zhHK.isl"
Name: "zhMO"; MessagesFile: "compiler:Default.isl,languages\zhMO.isl"

[Tasks]
Name: pages; Description: "{cm:Clean}"; GroupDescription: "{cm:CleanWhy}"
Name: desktop; Description: "{cm:Desktop}"; GroupDescription: "{cm:Icon}"

[Files]
Source: "..\dist\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autodesktop}\Ad Blocker & Porn Blocker"; Filename: "{app}\AdBlocker.exe"; Tasks: desktop
Name: "{group}\Ad Blocker & Porn Blocker"; Filename: "{app}\AdBlocker.exe"

[Registry]
Root: HKLM; Subkey: "SOFTWARE\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "AdBlockerGhost"; ValueData: """{app}\AdBlocker.exe"" --quiet"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\AdBlocker.Pages.exe"; Parameters: "--setup-no"; Flags: runhidden runasoriginaluser; Tasks: not pages
Filename: "{app}\AdBlocker.exe"; Description: "{cm:Start}"; Flags: nowait runasoriginaluser postinstall; Check: Works

[UninstallRun]
Filename: "{app}\AdBlocker.Pages.exe"; Parameters: "--undo"; RunOnceId: "Pages"; Flags: runhidden
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\install.ps1"" -Remove -Everything"; RunOnceId: "Service"; Flags: runhidden

; What the app wrote for itself: choices, daily numbers and its own certificate file. An update does not come here.
[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\AdBlockerGhost"
Type: filesandordirs; Name: "{commonappdata}\AdBlockerGhost"

[Messages]
en.WelcomeLabel2=This puts a small ad blocker on your PC.%n%nIt sets the DNS of this PC to itself, and puts your own setting back when you remove it.
ar.WelcomeLabel2=يضع هذا البرنامج مانع إعلانات صغيرًا على الكمبيوتر.%n%nيضبط DNS لهذا الكمبيوتر على نفسه، ويعيد إعدادك السابق عند إزالته.
de.WelcomeLabel2=Damit kommt ein kleiner Werbeblocker auf Ihren PC.%n%nEr stellt das DNS dieses PCs auf sich selbst um und stellt Ihre eigene Einstellung wieder her, wenn Sie ihn entfernen.
es.WelcomeLabel2=Esto pone un pequeño bloqueador de anuncios en tu PC.%n%nAjusta el DNS de este PC a sí mismo y restaura tu configuración cuando lo quitas.
fr.WelcomeLabel2=Ceci installe un petit bloqueur de publicités sur votre PC.%n%nIl règle le DNS de ce PC sur lui-même et rétablit votre propre réglage quand vous le supprimez.
it.WelcomeLabel2=Questo mette un piccolo blocco annunci sul tuo PC.%n%nImposta il DNS di questo PC su se stesso e ripristina la tua impostazione quando lo rimuovi.
pl.WelcomeLabel2=Ten program instaluje na komputerze mały bloker reklam.%n%nUstawia DNS tego komputera na siebie i przywraca Twoje ustawienie po usunięciu.
pt.WelcomeLabel2=Isto coloca um pequeno bloqueador de anúncios no seu PC.%n%nEle ajusta o DNS deste PC para si mesmo e devolve a sua configuração quando você o remove.
ru.WelcomeLabel2=Эта программа установит на компьютер небольшой блокировщик рекламы.%n%nОн направляет DNS этого компьютера на себя и возвращает вашу настройку при удалении.
tr.WelcomeLabel2=Bu, bilgisayarınıza küçük bir reklam engelleyici kurar.%n%nBu bilgisayarın DNS ayarını kendisine yönlendirir ve kaldırdığınızda kendi ayarınızı geri getirir.
ja.WelcomeLabel2=この PC に小さな広告ブロッカーをインストールします。%n%nこの PC の DNS はこのアプリに設定されます。アンインストールすると、元の設定に戻ります。
ko.WelcomeLabel2=이 PC에 작은 광고 차단기를 설치합니다.%n%n이 PC의 DNS를 이 앱으로 설정하며, 앱을 제거하면 원래 설정으로 되돌립니다.
th.WelcomeLabel2=โปรแกรมนี้จะติดตั้งตัวบล็อกโฆษณาขนาดเล็กลงในพีซีของคุณ%n%nแอปจะตั้งค่า DNS ของพีซีเครื่องนี้ให้ชี้มาที่ตัวแอปเอง และจะคืนค่าเดิมของคุณเมื่อคุณถอนการติดตั้ง
ta.WelcomeLabel2=இது உங்கள் கணினியில் ஒரு சிறிய விளம்பரத் தடுப்பானை நிறுவும்.%n%nஇந்தக் கணினியின் DNS அமைப்பை இது தனக்கு மாற்றிக்கொள்ளும், இதை அகற்றும்போது உங்கள் பழைய அமைப்பை மீண்டும் வைத்துவிடும்.
he.WelcomeLabel2=ההתקנה הזאת מוסיפה למחשב שלך חוסם פרסומות קטן.%n%nהוא מגדיר את עצמו כשרת ה-DNS של המחשב, ומחזיר את ההגדרה הקודמת שלך כשמסירים אותו.
nl.WelcomeLabel2=Hiermee zet je een kleine adblocker op je pc.%n%nDe app stelt zichzelf in als DNS van deze pc en zet je eigen instelling terug als je hem verwijdert.
sv.WelcomeLabel2=Det här installerar en liten reklamblockerare på datorn.%n%nDen ställer in sig själv som datorns DNS och återställer din egen inställning när du tar bort den.
nb.WelcomeLabel2=Dette installerer en liten reklameblokkerer på PC-en.%n%nDen setter seg selv som DNS for denne PC-en, og setter tilbake din egen innstilling når du fjerner den.
da.WelcomeLabel2=Dette installerer en lille reklameblokering på din pc.%n%nDen angiver sig selv som pc'ens DNS og gendanner din egen indstilling, når du fjerner den.
fi.WelcomeLabel2=Tämä asentaa tietokoneeseesi pienen mainosten esto-ohjelman.%n%nSe asettaa itsensä tietokoneen DNS-palvelimeksi ja palauttaa oman asetuksesi, kun poistat sen.
cs.WelcomeLabel2=Do počítače se nainstaluje malý blokátor reklam.%n%nServer DNS tohoto počítače nastaví sám na sebe a při odebrání vrátí vaše původní nastavení.
sk.WelcomeLabel2=Do počítača sa nainštaluje malý blokovač reklám.%n%nServer DNS tohto počítača nastaví sám na seba a pri odstránení vráti vaše pôvodné nastavenie.
hu.WelcomeLabel2=Egy kis reklámblokkolót telepít a számítógépre.%n%nA számítógép DNS-beállítását saját magára állítja, eltávolításkor pedig visszaállítja az Ön eredeti beállítását.
sl.WelcomeLabel2=V računalnik boste namestili majhen blokator oglasov.%n%nAplikacija DNS tega računalnika nastavi nase, ob odstranitvi pa povrne vašo prvotno nastavitev.
uk.WelcomeLabel2=Ця програма встановить на ваш комп’ютер невеликий блокувальник реклами.%n%nВона спрямовує DNS цього комп’ютера на себе й повертає ваше власне налаштування, коли ви її видаляєте.
bg.WelcomeLabel2=Това ще инсталира малка програма за блокиране на реклами на компютъра ви.%n%nТя насочва DNS на този компютър към себе си и връща вашата настройка, когато я премахнете.
ca.WelcomeLabel2=Això instal·la un petit blocador d’anuncis a l’ordinador.%n%nFa que el DNS d’aquest ordinador apunti a l’aplicació mateixa i restableix la vostra configuració quan la desinstal·leu.
ptPT.WelcomeLabel2=Isto instala um pequeno bloqueador de anúncios no seu PC.%n%nDefine-se a si próprio como DNS deste PC e repõe a sua definição quando o remover.
hy.WelcomeLabel2=Ձեր համակարգչում կտեղադրվի գովազդի փոքրիկ արգելափակիչ։%n%nԱյն այս համակարգչի DNS-ն ուղղում է դեպի իրեն, իսկ հեռացնելիս վերականգնում է ձեր նախկին կարգավորումը։

[CustomMessages]
en.Clean=Remove empty ad boxes and YouTube ads in Chrome and Edge (recommended)
en.CleanWhy=For this, the app opens pages on this PC and cleans them. It needs its own certificate, made on this PC, which never leaves it. Banks, sign-ins and messages are left closed.
en.Desktop=Put an icon on the desktop
en.Icon=Icon
en.Start=Start the ghost
en.NotStarted=Blocking could not start, so your internet setting was put back. Another program may be using DNS on this PC, for example a VPN.
ar.Clean=إزالة مربعات الإعلانات الفارغة وإعلانات YouTube في Chrome وEdge (موصى به)
ar.CleanWhy=لهذا الغرض يفتح التطبيق الصفحات على هذا الكمبيوتر وينظفها. يحتاج إلى شهادة خاصة به تُنشأ على هذا الكمبيوتر ولا تغادره أبدًا. تبقى صفحات البنوك وتسجيل الدخول والرسائل مغلقة.
ar.Desktop=وضع رمز على سطح المكتب
ar.Icon=الرمز
ar.Start=تشغيل الشبح
ar.NotStarted=تعذر بدء الحظر، لذلك أُعيد إعداد الإنترنت السابق. ربما يستخدم برنامج آخر DNS على هذا الكمبيوتر، مثل VPN.
de.Clean=Leere Werbekästen und YouTube-Werbung in Chrome und Edge entfernen (empfohlen)
de.CleanWhy=Dafür öffnet die App Seiten auf diesem PC und säubert sie. Sie braucht ein eigenes Zertifikat, das auf diesem PC entsteht und ihn nie verlässt. Banken, Anmeldungen und Nachrichten bleiben geschlossen.
de.Desktop=Symbol auf den Desktop legen
de.Icon=Symbol
de.Start=Den Geist starten
de.NotStarted=Das Blockieren konnte nicht starten, deshalb wurde Ihre Internet-Einstellung wiederhergestellt. Vielleicht benutzt ein anderes Programm DNS auf diesem PC, zum Beispiel ein VPN.
es.Clean=Quitar recuadros de anuncios vacíos y anuncios de YouTube en Chrome y Edge (recomendado)
es.CleanWhy=Para ello, la aplicación abre las páginas en este PC y las limpia. Necesita su propio certificado, creado en este PC, del que nunca sale. Los bancos, los inicios de sesión y los mensajes quedan cerrados.
es.Desktop=Poner un icono en el escritorio
es.Icon=Icono
es.Start=Iniciar el fantasma
es.NotStarted=No se pudo iniciar el bloqueo, así que se restauró tu configuración de internet. Puede que otro programa use el DNS en este PC, por ejemplo una VPN.
fr.Clean=Retirer les cadres publicitaires vides et les publicités YouTube dans Chrome et Edge (recommandé)
fr.CleanWhy=Pour cela, l’application ouvre les pages sur ce PC et les nettoie. Elle a besoin de son propre certificat, créé sur ce PC et qui ne le quitte jamais. Les banques, les connexions et les messages restent fermés.
fr.Desktop=Mettre une icône sur le bureau
fr.Icon=Icône
fr.Start=Démarrer le fantôme
fr.NotStarted=Le blocage n’a pas pu démarrer, votre réglage internet a donc été rétabli. Un autre programme utilise peut-être le DNS sur ce PC, par exemple un VPN.
it.Clean=Togli i riquadri pubblicitari vuoti e gli annunci di YouTube in Chrome ed Edge (consigliato)
it.CleanWhy=Per farlo, l’app apre le pagine su questo PC e le pulisce. Ha bisogno di un proprio certificato, creato su questo PC, da cui non esce mai. Banche, accessi e messaggi restano chiusi.
it.Desktop=Metti un’icona sul desktop
it.Icon=Icona
it.Start=Avvia il fantasma
it.NotStarted=Il blocco non è partito, quindi la tua impostazione internet è stata ripristinata. Forse un altro programma usa il DNS su questo PC, per esempio una VPN.
pl.Clean=Usuwaj puste ramki reklam i reklamy na YouTube w Chrome i Edge (zalecane)
pl.CleanWhy=W tym celu aplikacja otwiera strony na tym komputerze i je czyści. Potrzebuje własnego certyfikatu, utworzonego na tym komputerze, który nigdy go nie opuszcza. Banki, logowania i wiadomości pozostają zamknięte.
pl.Desktop=Umieść ikonę na pulpicie
pl.Icon=Ikona
pl.Start=Uruchom duszka
pl.NotStarted=Nie udało się uruchomić blokowania, więc przywrócono Twoje ustawienie internetu. Być może inny program używa DNS na tym komputerze, na przykład VPN.
pt.Clean=Remover caixas de anúncios vazias e anúncios do YouTube no Chrome e no Edge (recomendado)
pt.CleanWhy=Para isso, o aplicativo abre as páginas neste PC e as limpa. Ele precisa de um certificado próprio, criado neste PC, que nunca sai dele. Bancos, logins e mensagens ficam fechados.
pt.Desktop=Colocar um ícone na área de trabalho
pt.Icon=Ícone
pt.Start=Iniciar o fantasma
pt.NotStarted=O bloqueio não pôde iniciar, então a sua configuração de internet foi restaurada. Talvez outro programa use o DNS neste PC, por exemplo uma VPN.
ru.Clean=Убирать пустые рекламные места и рекламу YouTube в Chrome и Edge (рекомендуется)
ru.CleanWhy=Для этого приложение открывает страницы на этом компьютере и очищает их. Ему нужен собственный сертификат, который создаётся на этом компьютере и никогда его не покидает. Банки, страницы входа и сообщения остаются закрытыми.
ru.Desktop=Поместить значок на рабочий стол
ru.Icon=Значок
ru.Start=Запустить призрака
ru.NotStarted=Блокировку не удалось запустить, поэтому ваша настройка интернета возвращена. Возможно, DNS на этом компьютере использует другая программа, например VPN.
tr.Clean=Chrome ve Edge’de boş reklam kutularını ve YouTube reklamlarını kaldır (önerilir)
tr.CleanWhy=Bunun için uygulama sayfaları bu bilgisayarda açar ve temizler. Bu bilgisayarda oluşturulan ve buradan hiç çıkmayan kendi sertifikasına ihtiyacı vardır. Bankalar, girişler ve mesajlar kapalı kalır.
tr.Desktop=Masaüstüne simge koy
tr.Icon=Simge
tr.Start=Hayaleti başlat
tr.NotStarted=Engelleme başlatılamadı, bu yüzden internet ayarınız geri getirildi. Bu bilgisayarda DNS’i başka bir program kullanıyor olabilir, örneğin bir VPN.
ja.Clean=Chrome と Edge で空の広告枠と YouTube の広告を取り除く（推奨）
ja.CleanWhy=そのために、アプリはこの PC 上でページを開いて広告を取り除きます。これには専用の証明書が必要です。証明書はこの PC で作られ、外に出ることはありません。銀行、ログイン、メッセージのページは開きません。
ja.Desktop=デスクトップにアイコンを置く
ja.Icon=アイコン
ja.Start=おばけを起動する
ja.NotStarted=ブロックを開始できなかったため、インターネットの設定を元に戻しました。VPN など、別のプログラムがこの PC の DNS を使用している可能性があります。
ko.Clean=Chrome과 Edge에서 빈 광고 상자와 YouTube 광고 없애기(권장)
ko.CleanWhy=이를 위해 앱이 이 PC에서 페이지를 열어 광고를 정리합니다. 여기에는 전용 인증서가 필요하며, 인증서는 이 PC에서 만들어지고 밖으로 나가지 않습니다. 은행, 로그인, 메시지 페이지는 열지 않습니다.
ko.Desktop=바탕 화면에 아이콘 만들기
ko.Icon=아이콘
ko.Start=유령 실행하기
ko.NotStarted=차단을 시작하지 못해 인터넷 설정을 원래대로 되돌렸습니다. VPN 같은 다른 프로그램이 이 PC의 DNS를 사용하고 있을 수 있습니다.
th.Clean=ลบกรอบโฆษณาว่างและโฆษณา YouTube ใน Chrome และ Edge (แนะนำ)
th.CleanWhy=ในการทำเช่นนี้ แอปจะเปิดหน้าเว็บบนพีซีเครื่องนี้แล้วนำโฆษณาออก จึงต้องใช้ใบรับรองของแอปเอง ซึ่งสร้างขึ้นบนพีซีเครื่องนี้และจะไม่ถูกส่งออกไปที่อื่น แอปจะไม่เปิดดูหน้าธนาคาร หน้าลงชื่อเข้าใช้ และข้อความ
th.Desktop=วางไอคอนบนเดสก์ท็อป
th.Icon=ไอคอน
th.Start=เริ่มเจ้าผีน้อย
th.NotStarted=เริ่มการบล็อกไม่ได้ จึงคืนค่าการตั้งค่าอินเทอร์เน็ตของคุณให้เป็นเหมือนเดิมแล้ว อาจมีโปรแกรมอื่นกำลังใช้ DNS บนพีซีเครื่องนี้อยู่ เช่น VPN
ta.Clean=Chrome மற்றும் Edge-இல் காலியான விளம்பரப் பெட்டிகளையும் YouTube விளம்பரங்களையும் நீக்கவும் (பரிந்துரைக்கப்படுகிறது)
ta.CleanWhy=இதற்காக ஆப்ஸ் இந்தக் கணினியிலேயே பக்கங்களைத் திறந்து சுத்தம் செய்யும். அதற்கு அதன் சொந்தச் சான்றிதழ் தேவை. அது இந்தக் கணினியிலேயே உருவாக்கப்படும், இதைவிட்டு வெளியே போகாது. வங்கி, உள்நுழைவு, மெசேஜ் பக்கங்கள் திறக்கப்படுவதில்லை.
ta.Desktop=டெஸ்க்டாப்பில் ஐகானை வைக்கவும்
ta.Icon=ஐகான்
ta.Start=பேயைத் தொடங்கவும்
ta.NotStarted=தடுப்பைத் தொடங்க முடியவில்லை, அதனால் உங்கள் இணைய அமைப்பு பழையபடி மாற்றப்பட்டது. இந்தக் கணினியில் வேறொரு நிரல் DNS-ஐப் பயன்படுத்தலாம், எடுத்துக்காட்டாக ஒரு VPN.
he.Clean=הסרת תיבות פרסומת ריקות ופרסומות YouTube ב-Chrome וב-Edge (מומלץ)
he.CleanWhy=לשם כך האפליקציה פותחת דפים במחשב הזה ומנקה אותם. היא צריכה אישור אבטחה משלה, שנוצר במחשב הזה ואף פעם לא יוצא ממנו. דפי בנקים, כניסה לחשבון והודעות נשארים סגורים.
he.Desktop=הוספת סמל לשולחן העבודה
he.Icon=סמל
he.Start=הפעלת רוח הרפאים
he.NotStarted=לא ניתן היה להפעיל את החסימה, ולכן הגדרת האינטרנט שלך הוחזרה. ייתכן שתוכנה אחרת משתמשת ב-DNS במחשב הזה, למשל VPN.
nl.Clean=Lege reclamevakken en YouTube-reclame verwijderen in Chrome en Edge (aanbevolen)
nl.CleanWhy=Hiervoor opent de app pagina’s op deze pc en schoont ze op. Daarvoor is een eigen certificaat nodig, dat op deze pc wordt gemaakt en de pc nooit verlaat. Banken, inlogpagina’s en berichten blijven gesloten.
nl.Desktop=Een pictogram op het bureaublad zetten
nl.Icon=Pictogram
nl.Start=Het spookje starten
nl.NotStarted=Het blokkeren kon niet starten, dus je internetinstelling is teruggezet. Misschien gebruikt een ander programma DNS op deze pc, bijvoorbeeld een VPN.
sv.Clean=Ta bort tomma reklamrutor och YouTube-reklam i Chrome och Edge (rekommenderas)
sv.CleanWhy=För detta öppnar appen sidor på den här datorn och städar dem. Den behöver ett eget certifikat, som skapas på datorn och aldrig lämnar den. Banker, inloggningar och meddelanden förblir stängda.
sv.Desktop=Lägg en ikon på skrivbordet
sv.Icon=Ikon
sv.Start=Starta spöket
sv.NotStarted=Blockeringen kunde inte starta, så din internetinställning har återställts. Ett annat program kanske använder DNS på datorn, till exempel ett VPN.
nb.Clean=Fjern tomme reklamebokser og YouTube-reklame i Chrome og Edge (anbefales)
nb.CleanWhy=For å gjøre dette åpner appen sider på denne PC-en og rydder dem. Den trenger sitt eget sertifikat, som lages på denne PC-en og aldri forlater den. Banker, innlogginger og meldinger forblir lukket.
nb.Desktop=Legg et ikon på skrivebordet
nb.Icon=Ikon
nb.Start=Start spøkelset
nb.NotStarted=Blokkeringen kunne ikke starte, så internettinnstillingen din er satt tilbake. Et annet program bruker kanskje DNS på denne PC-en, for eksempel en VPN.
da.Clean=Fjern tomme reklamefelter og YouTube-reklamer i Chrome og Edge (anbefales)
da.CleanWhy=Til dette åbner appen sider på denne pc og rydder op på dem. Den skal bruge sit eget certifikat, som oprettes på denne pc og aldrig forlader den. Banker, loginsider og beskeder forbliver lukkede.
da.Desktop=Læg et ikon på skrivebordet
da.Icon=Ikon
da.Start=Start spøgelset
da.NotStarted=Blokeringen kunne ikke starte, så din internetindstilling er gendannet. Et andet program bruger måske DNS på denne pc, for eksempel en VPN.
fi.Clean=Poista tyhjät mainoslaatikot ja YouTube-mainokset Chromessa ja Edgessä (suositus)
fi.CleanWhy=Tätä varten sovellus avaa sivut tällä tietokoneella ja siistii ne. Se tarvitsee oman varmenteen, joka luodaan tällä tietokoneella eikä koskaan poistu siltä. Pankkeja, kirjautumissivuja ja viestejä ei avata.
fi.Desktop=Lisää kuvake työpöydälle
fi.Icon=Kuvake
fi.Start=Käynnistä kummitus
fi.NotStarted=Esto ei käynnistynyt, joten internetasetuksesi palautettiin. Jokin toinen ohjelma, esimerkiksi VPN, saattaa käyttää DNS:ää tällä tietokoneella.
cs.Clean=Odstraňovat prázdné reklamní rámečky a reklamy na YouTube v Chromu a Edgi (doporučeno)
cs.CleanWhy=Aplikace kvůli tomu stránky v tomto počítači otevírá a čistí. Potřebuje k tomu vlastní certifikát, který se vytvoří v tomto počítači a nikdy ho neopustí. Banky, přihlašování a zprávy zůstávají zavřené.
cs.Desktop=Umístit ikonu na plochu
cs.Icon=Ikona
cs.Start=Spustit ducha
cs.NotStarted=Blokování se nepodařilo spustit, proto bylo vráceno původní nastavení internetu. DNS v tomto počítači možná používá jiný program, například VPN.
sk.Clean=Odstraňovať prázdne reklamné rámčeky a reklamy na YouTube v prehliadačoch Chrome a Edge (odporúča sa)
sk.CleanWhy=Aplikácia na to stránky v tomto počítači otvára a čistí. Potrebuje vlastný certifikát, ktorý sa vytvorí v tomto počítači a nikdy ho neopustí. Banky, prihlasovanie a správy zostávajú zatvorené.
sk.Desktop=Umiestniť ikonu na pracovnú plochu
sk.Icon=Ikona
sk.Start=Spustiť ducha
sk.NotStarted=Blokovanie sa nepodarilo spustiť, preto sa obnovilo pôvodné nastavenie internetu. DNS v tomto počítači možno používa iný program, napríklad VPN.
hu.Clean=Üres reklámkeretek és YouTube-reklámok eltávolítása a Chrome-ban és az Edge-ben (ajánlott)
hu.CleanWhy=Ehhez az alkalmazás ezen a számítógépen megnyitja és megtisztítja az oldalakat. Saját tanúsítványra van szüksége, amely ezen a számítógépen készül, és soha nem hagyja el azt. A bankok, a bejelentkezések és az üzenetek zárva maradnak.
hu.Desktop=Ikon elhelyezése az asztalon
hu.Icon=Ikon
hu.Start=A szellem indítása
hu.NotStarted=A tiltást nem sikerült elindítani, ezért az eredeti internetbeállítás visszaállt. Lehet, hogy egy másik program, például egy VPN használja a DNS-t ezen a számítógépen.
sl.Clean=Odstranjuj prazne oglasne okvirje in oglase na YouTubu v brskalnikih Chrome in Edge (priporočeno)
sl.CleanWhy=Aplikacija za to v tem računalniku odpira strani in jih čisti. Potrebuje svoje potrdilo, ki se ustvari v tem računalniku in ga nikoli ne zapusti. Banke, prijave in sporočila ostanejo zaprti.
sl.Desktop=Dodaj ikono na namizje
sl.Icon=Ikona
sl.Start=Zaženi duhca
sl.NotStarted=Blokiranja ni bilo mogoče zagnati, zato je bila povrnjena vaša internetna nastavitev. DNS v tem računalniku morda uporablja drug program, na primer VPN.
uk.Clean=Прибирати порожні рекламні місця та рекламу на YouTube в Chrome та Edge (рекомендовано)
uk.CleanWhy=Для цього програма відкриває сторінки на цьому комп’ютері й очищає їх. Їй потрібен власний сертифікат, який створюється на цьому комп’ютері й ніколи його не залишає. Банки, сторінки входу та повідомлення залишаються закритими.
uk.Desktop=Додати значок на робочий стіл
uk.Icon=Значок
uk.Start=Запустити привида
uk.NotStarted=Не вдалося запустити блокування, тому ваше налаштування інтернету повернено. Можливо, DNS на цьому комп’ютері використовує інша програма, наприклад VPN.
bg.Clean=Премахване на празните рекламни места и рекламите в YouTube в Chrome и Edge (препоръчително)
bg.CleanWhy=За целта приложението отваря страниците на този компютър и ги почиства. Нужен му е собствен сертификат, който се създава на този компютър и никога не го напуска. Банките, страниците за вход и съобщенията остават затворени.
bg.Desktop=Добавяне на икона на работния плот
bg.Icon=Икона
bg.Start=Стартиране на призрака
bg.NotStarted=Блокирането не можа да започне, затова настройката ви за интернет е върната. Възможно е друга програма на този компютър да използва DNS, например VPN.
ca.Clean=Treu els requadres d’anuncis buits i els anuncis del YouTube al Chrome i a l’Edge (recomanat)
ca.CleanWhy=Per fer-ho, l’aplicació obre les pàgines en aquest ordinador i les neteja. Necessita un certificat propi, creat en aquest ordinador, d’on no surt mai. Els bancs, els inicis de sessió i els missatges es deixen tancats.
ca.Desktop=Posa una icona a l’escriptori
ca.Icon=Icona
ca.Start=Inicia el fantasma
ca.NotStarted=No s’ha pogut iniciar el blocatge i, per això, s’ha restablert la vostra configuració d’Internet. Potser un altre programa fa servir el DNS en aquest ordinador, per exemple una VPN.
ptPT.Clean=Remover as caixas de anúncios vazias e os anúncios do YouTube no Chrome e no Edge (recomendado)
ptPT.CleanWhy=Para isso, a aplicação abre as páginas neste PC e limpa-as. Precisa de um certificado próprio, criado neste PC, de onde nunca sai. Os bancos, os inícios de sessão e as mensagens ficam fechados.
ptPT.Desktop=Colocar um ícone no ambiente de trabalho
ptPT.Icon=Ícone
ptPT.Start=Iniciar o fantasma
ptPT.NotStarted=Não foi possível iniciar o bloqueio, por isso a sua definição de Internet foi reposta. Outro programa pode estar a usar o DNS neste PC, por exemplo uma VPN.
hy.Clean=Հեռացնել գովազդի դատարկ տեղերը և YouTube-ի գովազդը Chrome-ում և Edge-ում (խորհուրդ է տրվում)
hy.CleanWhy=Դրա համար հավելվածը բացում է էջերն այս համակարգչում և մաքրում դրանք։ Դրան պետք է սեփական հավաստագիր, որը ստեղծվում է այս համակարգչում և երբեք դուրս չի գալիս այստեղից։ Բանկերի, մուտքի և հաղորդագրությունների էջերին այն չի դիպչում։
hy.Desktop=Պատկերակ տեղադրել աշխատասեղանին
hy.Icon=Պատկերակ
hy.Start=Գործարկել ուրվականին
hy.NotStarted=Արգելափակումը չհաջողվեց գործարկել, ուստի ձեր ինտերնետի կարգավորումը վերականգնվեց։ Հնարավոր է՝ այս համակարգչում այլ ծրագիր է օգտագործում DNS-ը, օրինակ՝ VPN-ը։

[Code]
var Done: Boolean;

function Works: Boolean;
begin
  Result := Done;
end;

{ Only the programs of this folder, never another one with the same name. }
procedure CloseOurs;
var Code: Integer;
begin
  Exec('powershell.exe', '-NoProfile -Command "Get-Process AdBlocker,AdBlocker.Pages -ErrorAction SilentlyContinue | Where-Object { $_.Path -like ''' + ExpandConstant('{app}') + '\*'' } | Stop-Process -Force"',
    '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer;
begin
  CloseOurs;
  if FileExists(ExpandConstant('{app}\install.ps1')) then
    Exec('powershell.exe', '-NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{app}\install.ps1') + '" -Remove', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var Code: Integer;
begin
  if CurStep = ssPostInstall then begin
    Done := Exec('powershell.exe', '-NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{app}\install.ps1') + '"', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
    { The service makes the certificate, so it has to run by now. }
    if Done and WizardIsTaskSelected('pages') then
      Exec(ExpandConstant('{app}\AdBlocker.Pages.exe'), '--setup-yes', '', SW_HIDE, ewWaitUntilTerminated, Code);
    if not Done then
      SuppressibleMsgBox(CustomMessage('NotStarted'), mbError, MB_OK, IDOK);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then CloseOurs;
end;
