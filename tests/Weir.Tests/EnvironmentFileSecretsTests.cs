using System.Collections;
using System.Text;
using Microsoft.Extensions.Configuration;
using Weir.Host.Configuration;
using Xunit;

namespace Weir.Tests;

public class EnvironmentFileSecretsTests : IDisposable
{
    /// <summary>Directory holding the temporary secret files of one test.</summary>
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "weir-file-secrets-" + Guid.NewGuid().ToString("N"));

    /// <summary>Creates the temporary directory used by the tests.</summary>
    public EnvironmentFileSecretsTests() => Directory.CreateDirectory(_directory);

    /// <summary>Removes the temporary directory and its files.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Writes a file into the temporary directory.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="content">The file content.</param>
    /// <returns>The full path.</returns>
    private string WriteSecret(string name, string content)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return path;
    }

    [Fact]
    public void Reads_File_Variables_Into_Configuration_Keys_And_Trims_Line_Endings()
    {
        var path = WriteSecret("jwt", "a-stable-signing-secret-value\r\n");

        var values = EnvironmentFileSecrets.Read(new Hashtable
        {
            ["Weir__Jwt__SigningKey_FILE"] = path,
            ["Weir__Admin__Username"] = "ignored-plain-variable",
            ["PATH"] = "ignored",
        });

        var pair = Assert.Single(values);
        Assert.Equal("Weir:Jwt:SigningKey", pair.Key);
        Assert.Equal("a-stable-signing-secret-value", pair.Value);
    }

    [Fact]
    public void File_Value_Overrides_A_Plain_Environment_Variable()
    {
        var path = WriteSecret("jwt", "from-file\n");
        var fileValues = EnvironmentFileSecrets.Read(new Hashtable { ["Weir__Jwt__SigningKey_FILE"] = path });

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new KeyValuePair<string, string?>("Weir:Jwt:SigningKey", "from-environment")])
            .AddInMemoryCollection(fileValues)
            .Build();

        Assert.Equal("from-file", configuration["Weir:Jwt:SigningKey"]);
    }

    [Fact]
    public void An_Empty_File_Yields_An_Empty_Value()
    {
        var path = WriteSecret("empty", string.Empty);

        var values = EnvironmentFileSecrets.Read(new Hashtable { ["Weir__Admin__Password_FILE"] = path });

        Assert.Equal(string.Empty, values["Weir:Admin:Password"]);
    }

    [Fact]
    public void Variable_Without_Value_Is_Rejected_By_Name()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            EnvironmentFileSecrets.Read(new Hashtable { ["Weir__Jwt__SigningKey_FILE"] = " " }));

        Assert.Contains("Weir__Jwt__SigningKey_FILE", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_File_Fails_Naming_The_Variable_And_Path()
    {
        var missing = Path.Combine(_directory, "does-not-exist");

        var exception = Assert.Throws<InvalidOperationException>(() =>
            EnvironmentFileSecrets.Read(new Hashtable { ["Weir__Jwt__SigningKey_FILE"] = missing }));

        Assert.Contains("Weir__Jwt__SigningKey_FILE", exception.Message, StringComparison.Ordinal);
        Assert.Contains(missing, exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Oversized_File_Is_Rejected()
    {
        var path = WriteSecret("huge", new string('x', EnvironmentFileSecrets.MaxFileBytes + 1));

        var exception = Assert.Throws<InvalidOperationException>(() =>
            EnvironmentFileSecrets.Read(new Hashtable { ["Weir__Jwt__SigningKey_FILE"] = path }));

        Assert.Contains("Weir__Jwt__SigningKey_FILE", exception.Message, StringComparison.Ordinal);
    }
}
