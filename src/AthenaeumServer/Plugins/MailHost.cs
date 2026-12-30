using Athenaeum.Plugins;
using AthenaeumServer.Hosting;

namespace AthenaeumServer.Plugins;

/// <summary>The mail server of the administrator, lent to plugins (<see cref="IMailHost"/>). They never see its password.</summary>
public class MailHost(Mailer mailer) : IMailHost
{
    public bool Ready => mailer.Ready;
    public async Task<string?> SendAsync(string to, string subject, string text, IReadOnlyList<MailFile>? files, CancellationToken ct)
    {
        if (files?.Sum(f => new FileInfo(f.Path).Length) > mailer.MostBytes) return "Ce fichier est trop lourd pour un courriel.";
        return await mailer.SendAsync(new Letter(to, subject, text, null, files?.Select(f => (f.Name, f.Mime, f.Path)).ToList()), ct);
    }
}
