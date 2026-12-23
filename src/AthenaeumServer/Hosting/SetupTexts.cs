using System.Globalization;

namespace AthenaeumServer.Hosting;

/// <summary>
/// What "AthenaeumServer setup" says, in the language of the system (the Windows display language, LANG on Linux).
/// The key is the English text. To add a language: its code in <see cref="Languages"/> and one text per line.
/// </summary>
public static class SetupTexts
{
    private static readonly string[] Languages = ["fr", "es", "it", "pt", "de", "ru", "ja", "ar"];

    private static readonly Dictionary<string, string[]> Texts = new()
    {
        ["  {0} setting(s) taken from {1}"] =
        [
            "  {0} réglage(s) repris de {1}",
            "  Ajustes tomados de {1}: {0}",
            "  Impostazioni prese da {1}: {0}",
            "  Configurações trazidas de {1}: {0}",
            "  Einstellungen übernommen aus {1}: {0}",
            "  Настроек взято из {1}: {0}",
            "  {1} から設定を{0}件引き継ぎました",
            "  إعدادات أُخذت من {1}: {0}",
        ],
        ["Invalid port: {0}"] =
        [
            "Port invalide : {0}",
            "Puerto no válido: {0}",
            "Porta non valida: {0}",
            "Porta inválida: {0}",
            "Ungültiger Port: {0}",
            "Неверный порт: {0}",
            "正しくないポート：{0}",
            "منفذ غير صالح: {0}",
        ],
        ["  data folder: "] =
        [
            "  dossier de données : ",
            "  carpeta de datos: ",
            "  cartella dei dati: ",
            "  pasta de dados: ",
            "  Datenordner: ",
            "  папка данных: ",
            "  データフォルダー：",
            "  مجلد البيانات: ",
        ],
        ["  (existing data reused: {0} library(ies), {1} user(s), {2} plugin(s))"] =
        [
            "  (données existantes réutilisées : {0} bibliothèque(s), {1} utilisateur(s), {2} plugin(s))",
            "  (datos existentes reutilizados: bibliotecas {0}, usuarios {1}, plugins {2})",
            "  (dati esistenti riutilizzati: librerie {0}, utenti {1}, plugin {2})",
            "  (dados existentes reaproveitados: bibliotecas {0}, usuários {1}, plugins {2})",
            "  (vorhandene Daten übernommen: Bibliotheken {0}, Benutzer {1}, Plugins {2})",
            "  (использованы имеющиеся данные: библиотек {0}, пользователей {1}, плагинов {2})",
            "  （既存のデータを使用：ライブラリ {0}、ユーザー {1}、プラグイン {2}）",
            "  (بيانات موجودة أُعيد استخدامها: المكتبات {0}، المستخدمون {1}، الإضافات {2})",
        ],
        ["(none)"] =
        [
            "(aucune)",
            "(ninguna)",
            "(nessuna)",
            "(nenhuma)",
            "(keine)",
            "(нет)",
            "（なし）",
            "(لا شيء)",
        ],
        ["  configuration created"] =
        [
            "  configuration créée",
            "  configuración creada",
            "  configurazione creata",
            "  configuração criada",
            "  Konfiguration erstellt",
            "  конфигурация создана",
            "  設定を作成しました",
            "  أُنشئ ملف الإعداد",
        ],
        ["  configuration updated"] =
        [
            "  configuration mise à jour",
            "  configuración actualizada",
            "  configurazione aggiornata",
            "  configuração atualizada",
            "  Konfiguration aktualisiert",
            "  конфигурация обновлена",
            "  設定を更新しました",
            "  حُدّث ملف الإعداد",
        ],
        ["Athenaeum Server is answering: "] =
        [
            "Athenaeum Server répond : ",
            "Athenaeum Server responde: ",
            "Athenaeum Server risponde: ",
            "O Athenaeum Server responde: ",
            "Athenaeum Server antwortet: ",
            "Athenaeum Server отвечает: ",
            "Athenaeum Serverが応答しています：",
            "Athenaeum Server يستجيب: ",
        ],
        ["Windows reserves ports {0}-{1} (Hyper-V / Docker / WSL): port {2} cannot be used. Choose another one."] =
        [
            "Windows réserve les ports {0}-{1} (Hyper-V / Docker / WSL) : le port {2} est inutilisable. Choisissez-en un autre.",
            "Windows reserva los puertos {0}-{1} (Hyper-V / Docker / WSL): el puerto {2} no se puede usar. Elige otro.",
            "Windows riserva le porte {0}-{1} (Hyper-V / Docker / WSL): la porta {2} non si può usare. Scegline un'altra.",
            "O Windows reserva as portas {0}-{1} (Hyper-V / Docker / WSL): a porta {2} não pode ser usada. Escolha outra.",
            "Windows reserviert die Ports {0}-{1} (Hyper-V / Docker / WSL): Port {2} ist nicht nutzbar. Wähle einen anderen.",
            "Windows резервирует порты {0}-{1} (Hyper-V / Docker / WSL): порт {2} использовать нельзя. Выберите другой.",
            "Windowsがポート {0}-{1} を予約しています（Hyper-V / Docker / WSL）。ポート {2} は使えません。別の番号にしてください。",
            "يحجز Windows المنافذ {0}-{1} (Hyper-V / Docker / WSL): لا يمكن استخدام المنفذ {2}. اختر غيره.",
        ],
        ["Port {0} is already used by another program."] =
        [
            "Le port {0} est déjà utilisé par un autre programme.",
            "El puerto {0} ya lo usa otro programa.",
            "La porta {0} è già usata da un altro programma.",
            "A porta {0} já é usada por outro programa.",
            "Port {0} wird schon von einem anderen Programm benutzt.",
            "Порт {0} уже занят другой программой.",
            "ポート {0} は別のプログラムが使っています。",
            "المنفذ {0} يستخدمه برنامج آخر.",
        ],
        ["  Windows service updated"] =
        [
            "  service Windows mis à jour",
            "  servicio de Windows actualizado",
            "  servizio di Windows aggiornato",
            "  serviço do Windows atualizado",
            "  Windows-Dienst aktualisiert",
            "  служба Windows обновлена",
            "  Windowsサービスを更新しました",
            "  حُدّثت خدمة Windows",
        ],
        ["  Windows service created (automatic start)"] =
        [
            "  service Windows créé (démarrage automatique)",
            "  servicio de Windows creado (inicio automático)",
            "  servizio di Windows creato (avvio automatico)",
            "  serviço do Windows criado (início automático)",
            "  Windows-Dienst erstellt (startet automatisch)",
            "  служба Windows создана (автозапуск)",
            "  Windowsサービスを作成しました（自動起動）",
            "  أُنشئت خدمة Windows (بدء تلقائي)",
        ],
        ["  firewall: no rule"] =
        [
            "  pare-feu : pas de règle",
            "  firewall: sin regla",
            "  firewall: nessuna regola",
            "  firewall: sem regra",
            "  Firewall: keine Regel",
            "  брандмауэр: без правила",
            "  ファイアウォール：規則なし",
            "  جدار الحماية: لا قاعدة",
        ],
        ["  firewall: TCP port {0} open ({1})"] =
        [
            "  pare-feu : port TCP {0} ouvert ({1})",
            "  firewall: puerto TCP {0} abierto ({1})",
            "  firewall: porta TCP {0} aperta ({1})",
            "  firewall: porta TCP {0} aberta ({1})",
            "  Firewall: TCP-Port {0} offen ({1})",
            "  брандмауэр: порт TCP {0} открыт ({1})",
            "  ファイアウォール：TCPポート {0} を開きました（{1}）",
            "  جدار الحماية: منفذ TCP ‏{0} مفتوح ({1})",
        ],
        ["everyone"] =
        [
            "tout le monde",
            "todos",
            "tutti",
            "todos",
            "alle",
            "для всех",
            "すべて",
            "للجميع",
        ],
        ["local network"] =
        [
            "réseau local",
            "red local",
            "rete locale",
            "rede local",
            "lokales Netz",
            "локальная сеть",
            "ローカルネットワーク",
            "الشبكة المحلية",
        ],
        ["  firewall: "] =
        [
            "  pare-feu : ",
            "  firewall: ",
            "  firewall: ",
            "  firewall: ",
            "  Firewall: ",
            "  брандмауэр: ",
            "  ファイアウォール：",
            "  جدار الحماية: ",
        ],
        ["Service and firewall rule removed."] =
        [
            "Service et règle de pare-feu supprimés.",
            "Servicio y regla del firewall eliminados.",
            "Servizio e regola del firewall rimossi.",
            "Serviço e regra do firewall removidos.",
            "Dienst und Firewall-Regel entfernt.",
            "Служба и правило брандмауэра удалены.",
            "サービスとファイアウォールの規則を削除しました。",
            "أُزيلت الخدمة وقاعدة جدار الحماية.",
        ],
        ["Data deleted: "] =
        [
            "Données supprimées : ",
            "Datos eliminados: ",
            "Dati eliminati: ",
            "Dados excluídos: ",
            "Daten gelöscht: ",
            "Данные удалены: ",
            "削除したデータ：",
            "حُذفت البيانات: ",
        ],
        ["The server is not answering."] =
        [
            "Le serveur ne répond pas.",
            "El servidor no responde.",
            "Il server non risponde.",
            "O servidor não responde.",
            "Der Server antwortet nicht.",
            "Сервер не отвечает.",
            "サーバーが応答しません。",
            "الخادم لا يستجيب.",
        ],
        ["  copy of the .exe installer taken over by the .msi package"] =
        [
            "  copie de l'installateur .exe reprise par le paquet .msi",
            "  copia del instalador .exe asumida por el paquete .msi",
            "  copia dell'installatore .exe presa in carico dal pacchetto .msi",
            "  cópia do instalador .exe assumida pelo pacote .msi",
            "  Kopie des .exe-Installationsprogramms vom .msi-Paket übernommen",
            "  копию установщика .exe принял пакет .msi",
            "  .exe インストーラーで入れたものを .msi パッケージが引き継ぎました",
            "  تولّت حزمة ‎.msi نسخة برنامج التثبيت ‎.exe",
        ],
    };

    /// <summary>The language of the system when it is one of ours, else "en".</summary>
    public static string Language
    {
        get
        {
            var l = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            return Array.IndexOf(Languages, l) >= 0 ? l : "en";
        }
    }

    /// <summary>The English text in the language of the system, with {0}, {1}... filled in.</summary>
    public static string T(string english, params object[] values)
    {
        var i = Array.IndexOf(Languages, Language);
        var text = i >= 0 && Texts.TryGetValue(english, out var all) ? all[i] : english;
        return values.Length > 0 ? string.Format(CultureInfo.InvariantCulture, text, values) : text;
    }
}
