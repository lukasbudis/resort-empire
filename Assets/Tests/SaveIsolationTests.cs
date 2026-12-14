using System;
using System.IO;
using NUnit.Framework;
using ResortEmpire;

// The test run never touches a save directory somebody else has set in RESORT_EMPIRE_SAVE_DIR:
// it works in its own temporary directory, deletes only that one and gives the variable back.
public class SaveIsolationTests
{
    private string ownDirectory;
    private string previousBackup;
    private string ownVariable;
    private string foreignDirectory;

    [SetUp]
    public void RememberVariables()
    {
        ownDirectory = Environment.GetEnvironmentVariable(GameSaveStore.SaveDirectoryVariable);
        previousBackup = Environment.GetEnvironmentVariable(TestSaveDirectory.PreviousDirectoryVariable);
        ownVariable = Environment.GetEnvironmentVariable(TestSaveDirectory.OwnDirectoryVariable);
        Assert.IsTrue(TestSaveDirectory.IsOwnDirectory(ownDirectory), $"The run saves to '{ownDirectory}'.");
    }

    [TearDown]
    public void RestoreVariables()
    {
        Environment.SetEnvironmentVariable(GameSaveStore.SaveDirectoryVariable, ownDirectory);
        Environment.SetEnvironmentVariable(TestSaveDirectory.PreviousDirectoryVariable, previousBackup);
        Environment.SetEnvironmentVariable(TestSaveDirectory.OwnDirectoryVariable, ownVariable);
        Directory.CreateDirectory(ownDirectory);
        if (foreignDirectory != null && Directory.Exists(foreignDirectory))
            Directory.Delete(foreignDirectory, true);
        foreignDirectory = null;
    }

    // "Backup_ResortEmpireTestSaves_..." has the prefix inside its name, not at its start.
    // "ResortEmpireTestSaves_..." looks exactly like a directory of a test run, but this run
    // did not create it.
    [TestCase("SomebodyElsesSaves_")]
    [TestCase("Backup_ResortEmpireTestSaves_")]
    [TestCase("ResortEmpireTestSaves_")]
    public void DirectorySetBeforeTheRunIsNeitherUsedNorDeletedAndComesBack(string name)
    {
        foreignDirectory = Path.Combine(Path.GetTempPath(), name + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(foreignDirectory);
        string foreignSave = Path.Combine(foreignDirectory, GameSaveStore.FileName);
        File.WriteAllText(foreignSave, "somebody else's game");

        // As at the start of a run in a process that already has the variable set.
        Environment.SetEnvironmentVariable(TestSaveDirectory.PreviousDirectoryVariable, null);
        Environment.SetEnvironmentVariable(GameSaveStore.SaveDirectoryVariable, foreignDirectory);

        string used = TestSaveDirectory.Ensure();

        Assert.AreNotEqual(foreignDirectory, used);
        Assert.IsTrue(TestSaveDirectory.IsOwnDirectory(used));
        Assert.AreEqual(used, GameSaveStore.SaveDirectory);

        // What the isolation does before and after every test.
        GameSaveStore.Delete();
        Assert.AreEqual("somebody else's game", File.ReadAllText(foreignSave));

        TestSaveDirectory.Remove();

        Assert.IsFalse(Directory.Exists(used), "The run left its own directory behind.");
        Assert.AreEqual("somebody else's game", File.ReadAllText(foreignSave));
        Assert.AreEqual(foreignDirectory, Environment.GetEnvironmentVariable(GameSaveStore.SaveDirectoryVariable));
        Assert.IsNull(Environment.GetEnvironmentVariable(TestSaveDirectory.PreviousDirectoryVariable));
        Assert.IsNull(Environment.GetEnvironmentVariable(TestSaveDirectory.OwnDirectoryVariable));
    }

    [Test]
    public void OwnDirectoryIsOnlyADirectoryInTempWhoseNameStartsWithThePrefix()
    {
        string temp = Path.GetTempPath();
        string own = Path.GetFileName(ownDirectory);
        string sameShape = TestSaveDirectory.DirectoryPrefix + "abc";

        Assert.IsTrue(TestSaveDirectory.IsOwnDirectory(ownDirectory));
        Assert.IsTrue(TestSaveDirectory.IsOwnDirectory(ownDirectory + Path.DirectorySeparatorChar));
        Assert.IsFalse(TestSaveDirectory.IsOwnDirectory(Path.Combine(temp, sameShape)), "A directory of the same shape is not ours.");
        Assert.IsFalse(TestSaveDirectory.IsOwnDirectory(Path.Combine(temp, "x" + own)));
        Assert.IsFalse(TestSaveDirectory.IsOwnDirectory(Path.Combine(temp, own, "saves")));
        Assert.IsFalse(TestSaveDirectory.IsOwnDirectory(Path.Combine(temp, "other", own)));
        Assert.IsFalse(TestSaveDirectory.IsOwnDirectory(null));
        Assert.IsFalse(TestSaveDirectory.IsOwnDirectory(string.Empty));
    }
}
