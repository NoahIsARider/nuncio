namespace Nuncio.Tool.Tests;

public sealed class ProcessNuncioInvokerTests
{
    [Fact]
    public void Invoke_ReturnsJsonAndExitCode()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory("nuncio-invoker-");
        try
        {
            var jsonPath = Path.Combine(directory.FullName, "report.json");
            File.WriteAllText(jsonPath, TestData.Clean);
            var script = WriteScript(
                directory.FullName,
                "fake-nuncio",
                "#!/bin/sh\ncat -- '" + jsonPath + "'\n");

            var result = new ProcessNuncioInvoker(script).Invoke("alice/example");

            Assert.Equal(TestData.Clean, result.Json);
            Assert.Equal("", result.StandardError);
            Assert.Equal(0, result.ExitCode);
        }
        finally
        {
            Directory.Delete(directory.FullName, recursive: true);
        }
    }

    [Fact]
    public void Invoke_KeepsJsonWhenNuncioExitsNonZero()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory("nuncio-invoker-");
        try
        {
            var jsonPath = Path.Combine(directory.FullName, "report.json");
            File.WriteAllText(jsonPath, TestData.Clean);
            var script = WriteScript(
                directory.FullName,
                "fake-nuncio",
                "#!/bin/sh\necho 'nuncio: warning' >&2\ncat -- '" + jsonPath + "'\nexit 4\n");

            var result = new ProcessNuncioInvoker(script).Invoke("alice/example");

            Assert.Equal(TestData.Clean, result.Json);
            Assert.Contains("nuncio: warning", result.StandardError);
            Assert.Equal(4, result.ExitCode);
        }
        finally
        {
            Directory.Delete(directory.FullName, recursive: true);
        }
    }

    [Fact]
    public void Invoke_MissingBinaryThrows()
    {
        var directory = Directory.CreateTempSubdirectory("nuncio-invoker-");
        try
        {
            var missing = Path.Combine(directory.FullName, "no-such-nuncio");

            var exception = Assert.Throws<NuncioInvokerException>(
                () => new ProcessNuncioInvoker(missing).Invoke("alice/example"));

            Assert.Contains("NUNCIO_BIN", exception.Message);
        }
        finally
        {
            Directory.Delete(directory.FullName, recursive: true);
        }
    }

    private static string WriteScript(string directory, string name, string contents)
    {
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, contents);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                path,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        return path;
    }
}
