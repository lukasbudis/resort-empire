using System;
using System.IO;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using ResortEmpire;

// SCRUM-181: testy nikdy nečítajú ani nezapisujú skutočnú uloženú hru vývojára.
// Premenná procesu RESORT_EMPIRE_SAVE_DIR presmeruje GameSaveStore do dočasného priečinka;
// prežije aj reload domény pri vstupe do Play Mode. Pred každým testom aj po ňom sa súbor zmaže,
// aby scénové testy (SimulationRunner.Awake v IslandScene) začínali novou hrou.
// Unity Test Framework neberie akcie z atribútov zostavy, len z typov nad testom; SetUpFixture
// bez namespace je nad každým testom zostavy, preto atribút sedí na ňom.
[SetUpFixture]
[SaveFileIsolation]
public class SaveIsolationSetup
{
    [OneTimeSetUp]
    public void RedirectSaveDirectory()
    {
        TestSaveDirectory.Ensure();
    }

    [OneTimeTearDown]
    public void RemoveSaveDirectory()
    {
        TestSaveDirectory.Remove();
    }
}

public static class TestSaveDirectory
{
    public const string DirectoryPrefix = "ResortEmpireTestSaves_";

    // Hodnota premennej, ktorú mal proces nastavenú pred testami. Je v premennej procesu,
    // lebo statické pole neprežije reload domény.
    public const string PreviousDirectoryVariable = "RESORT_EMPIRE_SAVE_DIR_BEFORE_TESTS";

    // Testy ukladajú vždy do vlastného dočasného priečinka. Priečinok, ktorý už v premennej
    // nastavil niekto iný, neprevezmú, nič v ňom nezmažú a po behu ho do premennej vrátia.
    public static string Ensure()
    {
        string directory = Environment.GetEnvironmentVariable(GameSaveStore.SaveDirectoryVariable);

        if (!IsOwnDirectory(directory))
        {
            if (!string.IsNullOrEmpty(directory))
                Environment.SetEnvironmentVariable(PreviousDirectoryVariable, directory);

            directory = Path.Combine(Path.GetTempPath(), DirectoryPrefix + Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable(GameSaveStore.SaveDirectoryVariable, directory);
        }

        Directory.CreateDirectory(directory);
        return directory;
    }

    public static void Remove()
    {
        string directory = Environment.GetEnvironmentVariable(GameSaveStore.SaveDirectoryVariable);
        string previous = Environment.GetEnvironmentVariable(PreviousDirectoryVariable);

        if (IsOwnDirectory(directory))
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);

            Environment.SetEnvironmentVariable(
                GameSaveStore.SaveDirectoryVariable, string.IsNullOrEmpty(previous) ? null : previous);
        }

        Environment.SetEnvironmentVariable(PreviousDirectoryVariable, null);
    }

    // Vlastný je len priečinok priamo v dočasnom priečinku systému, ktorého meno sa začína
    // našou predponou. Zhoda kdekoľvek inde v ceste nestačí.
    public static bool IsOwnDirectory(string directory)
    {
        if (string.IsNullOrEmpty(directory))
            return false;

        try
        {
            string full = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            return Path.GetFileName(full).StartsWith(DirectoryPrefix, StringComparison.Ordinal) &&
                string.Equals(Path.GetDirectoryName(full), temp, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException ||
            exception is PathTooLongException)
        {
            return false;
        }
    }
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class SaveFileIsolationAttribute : Attribute, ITestAction
{
    public ActionTargets Targets => ActionTargets.Test;

    public void BeforeTest(ITest test)
    {
        // Najprv presmerovanie, až potom mazanie: Delete bez neho by zmazal skutočnú uloženú hru.
        TestSaveDirectory.Ensure();

        // Unity Test Framework volá BeforeTest až po [UnitySetUp]. Test, ktorý si v ňom už
        // načítal scénu v Play Mode, má vtedy na disku vlastnú uloženú hru a tú mu nemažeme;
        // začína s čistým priečinkom vďaka AfterTest predchádzajúceho testu.
        if (!UnityEngine.Application.isPlaying)
            GameSaveStore.Delete();
    }

    public void AfterTest(ITest test)
    {
        TestSaveDirectory.Ensure();
        GameSaveStore.Delete();
    }
}
