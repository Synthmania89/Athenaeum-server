namespace AthenaeumServer.Hosting;

/// <summary>The words of the letters that the server itself sends, in the language of the person who reads them.</summary>
public static class Letters
{
    public sealed record Words(string Subject, string Title, string Text, string Button);
    private static readonly Dictionary<string, (Words Password, Words Trial)> All = new()
    {
        ["en"] = (new("{0}: a new password", "A new password", "{0}, somebody asked for a new password for this account. The link is good for one hour and works once. If it was not you, do nothing: your password stays the same.", "Choose my password"),
            new("{0}: trial", "All is well", "The mail of this server works.", "")),
        ["fr"] = (new("{0} : un nouveau mot de passe", "Un nouveau mot de passe", "{0}, quelqu'un a demandé un nouveau mot de passe pour ce compte. Le lien est bon une heure et ne sert qu'une fois. Si ce n'est pas vous, ne faites rien : votre mot de passe reste le même.", "Choisir mon mot de passe"),
            new("{0} : essai", "Tout va bien", "Le courriel de ce serveur fonctionne.", "")),
        ["es"] = (new("{0}: una contraseña nueva", "Una contraseña nueva", "{0}, alguien ha pedido una contraseña nueva para esta cuenta. El enlace vale una hora y solo sirve una vez. Si no has sido tú, no hagas nada: tu contraseña sigue igual.", "Elegir mi contraseña"),
            new("{0}: prueba", "Todo va bien", "El correo de este servidor funciona.", "")),
        ["it"] = (new("{0}: una nuova password", "Una nuova password", "{0}, qualcuno ha chiesto una nuova password per questo account. Il link vale un'ora e funziona una volta sola. Se non sei stato tu, non fare nulla: la tua password resta la stessa.", "Scegli la mia password"),
            new("{0}: prova", "Tutto bene", "La posta di questo server funziona.", "")),
        ["pt"] = (new("{0}: uma nova senha", "Uma nova senha", "{0}, alguém pediu uma nova senha para esta conta. O link vale por uma hora e serve uma só vez. Se não foi você, não faça nada: sua senha continua a mesma.", "Escolher minha senha"),
            new("{0}: teste", "Tudo certo", "O e-mail deste servidor funciona.", "")),
        ["de"] = (new("{0}: ein neues Passwort", "Ein neues Passwort", "{0}, jemand hat für dieses Konto ein neues Passwort angefordert. Der Link gilt eine Stunde und nur einmal. Warst du es nicht, tu nichts: Dein Passwort bleibt gleich.", "Mein Passwort wählen"),
            new("{0}: Test", "Alles in Ordnung", "Die E-Mail dieses Servers funktioniert.", "")),
        ["ru"] = (new("{0}: новый пароль", "Новый пароль", "{0}, кто-то запросил новый пароль для этого аккаунта. Ссылка действует час и только один раз. Если это были не вы, ничего не делайте: пароль останется прежним.", "Выбрать пароль"),
            new("{0}: проверка", "Всё в порядке", "Почта этого сервера работает.", "")),
        ["ja"] = (new("{0}: 新しいパスワード", "新しいパスワード", "{0} さん、このアカウントの新しいパスワードが依頼されました。リンクは1時間有効で、一度だけ使えます。心当たりがなければ何もしないでください。パスワードはそのままです。", "パスワードを決める"),
            new("{0}: テスト", "問題ありません", "このサーバーのメールは正しく動いています。", "")),
        ["ar"] = (new("{0}: كلمة مرور جديدة", "كلمة مرور جديدة", "{0}، طلب شخص كلمة مرور جديدة لهذا الحساب. الرابط صالح لساعة ويعمل مرة واحدة. إن لم تكن أنت فلا تفعل شيئًا: تبقى كلمة مرورك كما هي.", "اختيار كلمة مروري"),
            new("{0}: تجربة", "كل شيء بخير", "بريد هذا الخادم يعمل.", "")),
    };

    /// <summary>What the person chose for themselves, then what the page they are on speaks, then English.</summary>
    private static (Words Password, Words Trial) Of(string? chosen, string? page) => All.TryGetValue(chosen ?? "", out var a) || All.TryGetValue(page ?? "", out a) ? a : All["en"];

    public static Letter Password(string to, string site, string name, string link, string? chosen, string? page)
    {
        var w = Of(chosen, page).Password; var text = string.Format(w.Text, name);
        return new(to, string.Format(w.Subject, site), $"{text}\n\n{link}", Mailer.Page(site, w.Title, text, w.Button, link));
    }
    public static Letter Trial(string to, string site, string? chosen, string? page)
    {
        var w = Of(chosen, page).Trial; return new(to, string.Format(w.Subject, site), w.Text, Mailer.Page(site, w.Title, w.Text));
    }
}
