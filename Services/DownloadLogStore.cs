using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Newtonsoft.Json;

namespace QBDL.Web.Services;

/// <summary>
/// Journal de téléchargement de chaque compte, conservé d'un redémarrage à l'autre dans
/// CONFIG_PATH/logs/&lt;identifiant du compte&gt;.jsonl. L'identifiant est la clé stable du compte
/// (UserAccount.Id) : un renommage ne change pas le fichier.
///
/// Format : une ligne du journal par ligne de fichier, encodée en chaîne JSON (UTF-8 sans BOM).
/// L'encodage garde intactes les lignes qui contiennent elles-mêmes un retour à la ligne (le
/// séparateur « === élément === » en commence un).
///
/// Écriture : les lignes sont ajoutées en fin de fichier, regroupées par rafales d'une demi-seconde,
/// par une seule tâche de fond, jamais sous le verrou de DownloadService. Le fichier n'est réécrit
/// d'un bloc (fichier temporaire puis remplacement) que lorsque la mémoire purge le journal : il ne
/// dépasse donc jamais la limite du journal en mémoire. Un arrêt brutal peut perdre la dernière
/// rafale, jamais rendre le fichier illisible : une ligne tronquée est écartée à la lecture, et le
/// fichier est alors réécrit proprement.
/// </summary>
public sealed class DownloadLogStore
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    // UserAccount.Id est un Guid au format « N » (32 caractères hexadécimaux). Toute autre forme
    // est hachée : un identifiant inattendu ne peut jamais désigner un chemin hors du dossier.
    private static readonly Regex SafeId = new("^[A-Za-z0-9_-]{1,64}$", RegexOptions.Compiled);

    private static readonly TimeSpan GroupDelay = TimeSpan.FromMilliseconds(500);

    private readonly string _dir;
    private readonly ILogger<DownloadLogStore> _logger;

    private abstract record Op(string OwnerId);
    private sealed record AppendOp(string OwnerId, string Line) : Op(OwnerId);
    private sealed record RewriteOp(string OwnerId, IReadOnlyList<string> Lines) : Op(OwnerId);
    private sealed record DeleteOp(string OwnerId) : Op(OwnerId);

    // Une seule lectrice : les opérations d'un compte s'appliquent dans l'ordre où elles ont été
    // demandées, c'est-à-dire l'ordre du journal en mémoire.
    private readonly Channel<Op> _ops = Channel.CreateUnbounded<Op>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _stopping = new();
    private readonly Task _pump;

    // Comptes supprimés : un élément annulé à la suppression peut encore écrire une ligne au journal
    // juste après. Sans cette liste, elle recréerait un fichier pour un compte qui n'existe plus.
    // Les identifiants ne sont jamais réutilisés.
    private readonly object _deletedGate = new();
    private readonly HashSet<string> _deleted = new(StringComparer.Ordinal);

    public DownloadLogStore(IHostApplicationLifetime lifetime, ILogger<DownloadLogStore> logger)
    {
        _logger = logger;
        var configPath = Environment.GetEnvironmentVariable("CONFIG_PATH") ?? "/config";
        _dir = Path.Combine(configPath, "logs");
        _pump = Task.Run(PumpAsync);

        // Écrit ce qui attend encore avant que le processus s'éteigne (docker stop).
        lifetime.ApplicationStopping.Register(Flush);
    }

    /// <summary>
    /// Journal enregistré d'un compte, au plus <paramref name="maxLines"/> lignes (les plus récentes).
    /// Fichier absent : journal vide. Fichier illisible : journal vide, et le fichier est remplacé.
    /// Ne lève jamais d'exception.
    /// </summary>
    public List<string> Load(string ownerId, int maxLines)
    {
        var lines = new List<string>();
        var path = PathFor(ownerId);
        try
        {
            if (!File.Exists(path)) return lines;

            var text = File.ReadAllText(path, Utf8);
            // Sans retour à la ligne final, la prochaine ligne ajoutée se collerait à la dernière.
            var clean = text.Length == 0 || text.EndsWith('\n');

            foreach (var raw in text.Split('\n'))
            {
                if (raw.Length == 0) continue;
                string? line = null;
                try { line = JsonConvert.DeserializeObject<string>(raw); }
                catch (JsonException) { }

                // Ligne tronquée par un arrêt brutal, ou modifiée à la main : écartée.
                if (line == null) { clean = false; continue; }
                lines.Add(line);
            }

            if (lines.Count > maxLines)
            {
                lines.RemoveRange(0, lines.Count - maxLines);
                clean = false;
            }

            if (!clean) Enqueue(new RewriteOp(ownerId, lines.ToList()));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Download log unreadable, starting with an empty log: {Path}", path);
            lines.Clear();
            Enqueue(new RewriteOp(ownerId, Array.Empty<string>()));
        }
        return lines;
    }

    /// <summary>Ajoute une ligne en fin de fichier (à la prochaine rafale).</summary>
    public void Append(string ownerId, string line) => Enqueue(new AppendOp(ownerId, line));

    /// <summary>Réécrit le fichier d'un bloc : après la purge du journal en mémoire.</summary>
    public void Replace(string ownerId, IReadOnlyList<string> lines) => Enqueue(new RewriteOp(ownerId, lines));

    /// <summary>« Effacer le journal » : le fichier est supprimé, un fichier absent valant un journal
    /// vide. Les lignes suivantes le recréent.</summary>
    public void Clear(string ownerId) => Enqueue(new DeleteOp(ownerId));

    /// <summary>Suppression du compte : le fichier est supprimé, et plus rien ne sera écrit pour ce
    /// compte jusqu'à l'arrêt du processus.</summary>
    public void Delete(string ownerId)
    {
        lock (_deletedGate) _deleted.Add(ownerId);
        _ops.Writer.TryWrite(new DeleteOp(ownerId));
    }

    private void Enqueue(Op op)
    {
        lock (_deletedGate)
            if (_deleted.Contains(op.OwnerId)) return;
        _ops.Writer.TryWrite(op);
    }

    private string PathFor(string ownerId) => Path.Combine(_dir, FileStemFor(ownerId) + ".jsonl");

    /// <summary>Nom de fichier d'un compte, sans extension : son identifiant, ou l'empreinte de
    /// celui-ci s'il contient autre chose que des lettres, chiffres, tirets et tirets bas. Partagé
    /// avec <see cref="DownloadQueueStore"/>.</summary>
    public static string FileStemFor(string ownerId) =>
        SafeId.IsMatch(ownerId)
            ? ownerId
            : Convert.ToHexString(SHA256.HashData(Utf8.GetBytes(ownerId))).ToLowerInvariant();

    private async Task PumpAsync()
    {
        var reader = _ops.Reader;
        try
        {
            while (await reader.WaitToReadAsync())
            {
                // Une rafale de lignes (début d'un album, fin d'une piste) part en une seule écriture.
                // Le délai est sauté à l'arrêt.
                try { await Task.Delay(GroupDelay, _stopping.Token); }
                catch (OperationCanceledException) { }

                var batch = new List<Op>();
                while (reader.TryRead(out var op)) batch.Add(op);
                Apply(batch);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Download log writer stopped; the log is no longer saved until the next restart");
        }
    }

    private void Apply(List<Op> batch)
    {
        var i = 0;
        while (i < batch.Count)
        {
            var op = batch[i];
            var next = i + 1;
            try
            {
                switch (op)
                {
                    case AppendOp first:
                    {
                        // Les ajouts consécutifs d'un même compte : un seul accès au fichier.
                        var text = new StringBuilder(Encode(first.Line)).Append('\n');
                        while (next < batch.Count && batch[next] is AppendOp more && more.OwnerId == first.OwnerId)
                        {
                            text.Append(Encode(more.Line)).Append('\n');
                            next++;
                        }
                        Directory.CreateDirectory(_dir);
                        File.AppendAllText(PathFor(first.OwnerId), text.ToString(), Utf8);
                        break;
                    }
                    case RewriteOp rewrite:
                    {
                        var text = new StringBuilder();
                        foreach (var line in rewrite.Lines) text.Append(Encode(line)).Append('\n');
                        Directory.CreateDirectory(_dir);
                        // Fichier temporaire puis remplacement : un arrêt pendant l'écriture laisse
                        // l'ancien fichier intact, jamais un fichier à moitié écrit.
                        var path = PathFor(rewrite.OwnerId);
                        var tmp = path + ".tmp";
                        File.WriteAllText(tmp, text.ToString(), Utf8);
                        File.Move(tmp, path, overwrite: true);
                        break;
                    }
                    case DeleteOp delete:
                    {
                        var path = PathFor(delete.OwnerId);
                        if (File.Exists(path)) File.Delete(path);
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                // Le journal en mémoire reste juste ; seul l'enregistrement de ces lignes est perdu.
                _logger.LogWarning(ex, "Could not save the download log of account {Owner}", op.OwnerId);
            }
            i = next;
        }
    }

    // Chaîne JSON sur une ligne : les retours à la ligne et caractères de contrôle sont échappés.
    private static string Encode(string line) => JsonConvert.ToString(line);

    private void Flush()
    {
        _ops.Writer.TryComplete();
        try { _stopping.Cancel(); } catch (ObjectDisposedException) { }
        try { _pump.Wait(TimeSpan.FromSeconds(3)); }
        catch (Exception) { /* déjà consigné par PumpAsync */ }
    }
}
