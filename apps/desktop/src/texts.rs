//! The words of the menu next to the clock. To add a language: its code in LANGUAGES and one text per line.

pub const LANGUAGES: [&str; 9] = ["en", "fr", "es", "it", "pt", "de", "ru", "ja", "ar"];

#[rustfmt::skip]
const TEXTS: [[&str; 9]; 8] = [
    ["Keep playing when I close the window", "Garder l'écoute quand je ferme la fenêtre", "Seguir sonando al cerrar la ventana", "Continua la riproduzione quando chiudo la finestra", "Continuar tocando quando eu fechar a janela", "Weiterspielen, wenn ich das Fenster schließe", "Продолжать воспроизведение, когда окно закрыто", "ウィンドウを閉じても再生を続ける", "متابعة التشغيل عند إغلاق النافذة"],
    ["Start with the computer", "Démarrer avec l'ordinateur", "Iniciar con el ordenador", "Avvia con il computer", "Iniciar com o computador", "Mit dem Computer starten", "Запускать вместе с компьютером", "コンピューターの起動時に開く", "البدء مع الحاسوب"],
    ["Open Athenaeum", "Ouvrir Athenaeum", "Abrir Athenaeum", "Apri Athenaeum", "Abrir o Athenaeum", "Athenaeum öffnen", "Открыть Athenaeum", "Athenaeumを開く", "فتح Athenaeum"],
    ["Play / pause", "Lecture / pause", "Reproducir / pausa", "Riproduci / pausa", "Reproduzir / pausar", "Wiedergabe / Pause", "Воспроизведение / пауза", "再生／一時停止", "تشغيل / إيقاف مؤقت"],
    ["Back 30 seconds", "Reculer de 30 secondes", "Retroceder 30 segundos", "Indietro di 30 secondi", "Voltar 30 segundos", "30 Sekunden zurück", "Назад на 30 секунд", "30秒戻る", "رجوع 30 ثانية"],
    ["Forward 30 seconds", "Avancer de 30 secondes", "Avanzar 30 segundos", "Avanti di 30 secondi", "Avançar 30 segundos", "30 Sekunden vor", "Вперёд на 30 секунд", "30秒進む", "تقديم 30 ثانية"],
    ["Change server", "Changer de serveur", "Cambiar de servidor", "Cambia server", "Trocar de servidor", "Server wechseln", "Сменить сервер", "サーバーを変える", "تغيير الخادم"],
    ["Quit", "Quitter", "Salir", "Esci", "Sair", "Beenden", "Выйти", "終了", "إنهاء"],
];

/// The language of the system when the app speaks it, else English ("de-CH", "pt_BR.UTF-8").
pub fn language(locale: &str) -> &'static str {
    let l = locale.to_lowercase();
    LANGUAGES.into_iter().find(|x| l.starts_with(x)).unwrap_or("en")
}

/// The English text in the given language.
pub fn text(lang: &str, english: &'static str) -> &'static str {
    let i = LANGUAGES.iter().position(|x| *x == lang).unwrap_or(0);
    TEXTS.iter().find(|r| r[0] == english).map_or(english, |r| r[i])
}
