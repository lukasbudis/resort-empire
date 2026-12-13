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
    public static string Ensure()
    {
        string directory = Environment.GetEnvironmentVariable(GameSaveStore.SaveDirectoryVariable);

        if (string.IsNullOrEmpty(directory))
        {
            directory = Path.Combine(Path.GetTempPath(), "ResortEmpireTestSaves_" + Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable(GameSaveStore.SaveDirectoryVariable, directory);
        }

        Directory.CreateDirectory(directory);
        return directory;
    }

    public static void Remove()
    {
        string directory = Environment.GetEnvironmentVariable(GameSaveStore.SaveDirectoryVariable);
        Environment.SetEnvironmentVariable(GameSaveStore.SaveDirectoryVariable, null);

        if (!string.IsNullOrEmpty(directory) && directory.Contains("ResortEmpireTestSaves_") && Directory.Exists(directory))
            Directory.Delete(directory, true);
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
