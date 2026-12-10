namespace Ouvrier;

/// <summary>Le nom de l'appli, et ce qui en dépend (dossier de données, noms Windows).</summary>
static class Brand
{
    public const string Name = "Les Gars du Bureau";
    /// <summary>Identifiant sans espaces : exécutable, dossiers, clés de registre, noms d'objets Windows.</summary>
    public const string Id = "LesGarsDuBureau";
    /// <summary>Ancien nom (« Ouvrier Falcom ») : on reprend ses données et on remplace son installation.</summary>
    public const string LegacyId = "OuvrierFalcom";

    public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Id);
    public static string LegacyDataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LegacyId);
    public static string DataFile(string name) => Path.Combine(DataDir, name);

    /// <summary>Premier lancement sous le nouveau nom : on recopie les données de l'ancien (sans toucher à l'original).</summary>
    public static void MigrateData()
    {
        try
        {
            if (Directory.Exists(DataDir) || !Directory.Exists(LegacyDataDir)) return;
            Directory.CreateDirectory(DataDir);
            foreach (var f in Directory.GetFiles(LegacyDataDir))
                File.Copy(f, Path.Combine(DataDir, Path.GetFileName(f)), false);
        }
        catch { }
    }

    /// <summary>
    /// À l'installation, l'ancienne version vient d'être arrêtée : on reprend ses derniers fichiers d'état
    /// (stats, icônes déménagées, photo de la disposition), puis on retire l'ancien dossier.
    /// L'équipe et les réglages choisis dans l'installateur sont gardés.
    /// </summary>
    public static void FinishMigration()
    {
        try
        {
            if (!Directory.Exists(LegacyDataDir)) return;
            Directory.CreateDirectory(DataDir);
            foreach (var name in new[] { "stats.ini", "moved.txt", "layout.txt" })
            {
                var src = Path.Combine(LegacyDataDir, name);
                if (File.Exists(src)) File.Copy(src, DataFile(name), true);
            }
            foreach (var f in Directory.GetFiles(LegacyDataDir))
            {
                var dst = DataFile(Path.GetFileName(f));
                if (!File.Exists(dst)) File.Copy(f, dst);
            }
            Directory.Delete(LegacyDataDir, true);
        }
        catch { }
    }
}
