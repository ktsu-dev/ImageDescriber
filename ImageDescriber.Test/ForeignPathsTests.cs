// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.ImageDescriber.Tests;

using System.Text.Json;

using ktsu.Semantics.Paths;
using ktsu.Semantics.Strings;

[TestClass]
public class ForeignPathsTests
{
	private static string ForeignAbsolutePath => OperatingSystem.IsWindows() ? "/home/me/a.jpg" : @"C:\Users\me\a.jpg";

	private static JsonSerializerOptions OptionsWith(ForeignPaths.KnownPathListConverter converter) => new()
	{
		Converters = { converter },
	};

	[TestMethod]
	public void ReadKeepsLocalPathsAndRecordsForeignOnes()
	{
		ForeignPaths.KnownPathListConverter converter = new();
		string local = Path.Combine(Path.GetTempPath(), "a.jpg");

		List<AbsoluteFilePath>? paths = JsonSerializer.Deserialize<List<AbsoluteFilePath>>(
			JsonSerializer.Serialize(new[] { ForeignAbsolutePath, local }), OptionsWith(converter));

		Assert.IsNotNull(paths);
		Assert.HasCount(1, paths);
		Assert.AreEqual(local, paths[0].WeakString);
		Assert.HasCount(1, converter.Dropped);
		Assert.AreEqual(ForeignAbsolutePath, converter.Dropped[0]);
	}

	[TestMethod]
	public void ReadReturnsNullForANullList() =>
		Assert.IsNull(JsonSerializer.Deserialize<List<AbsoluteFilePath>>("null", OptionsWith(new())));

	[TestMethod]
	public void ReadKeepsANullItemForRepairNullFieldsToRemove()
	{
		List<AbsoluteFilePath>? paths = JsonSerializer.Deserialize<List<AbsoluteFilePath>>("[null]", OptionsWith(new()));

		Assert.IsNotNull(paths);
		Assert.HasCount(1, paths);
		Assert.IsNull(paths[0]);
	}

	[TestMethod]
	[DataRow("\"/a.jpg\"")]
	[DataRow("[1]")]
	[DataRow("[[\"/a.jpg\"]]")]
	public void ReadRejectsAnythingButAnArrayOfStrings(string json) =>
		Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<List<AbsoluteFilePath>>(json, OptionsWith(new())));

	[TestMethod]
	public void ReadStillRejectsARelativePath() =>
		Assert.ThrowsExactly<ArgumentException>(
			() => JsonSerializer.Deserialize<List<AbsoluteFilePath>>("[\"relative/a.jpg\"]", OptionsWith(new())));

	[TestMethod]
	public void WriteWritesEachPathAsAString()
	{
		string local = Path.Combine(Path.GetTempPath(), "a.jpg");
		List<AbsoluteFilePath> paths = [local.As<AbsoluteFilePath>()];

		string json = JsonSerializer.Serialize(paths, OptionsWith(new()));

		Assert.AreEqual(JsonSerializer.Serialize(new[] { local }), json);
	}
}
