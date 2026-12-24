// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.ImageDescriber.Tests;

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

using System.IO.Abstractions.TestingHelpers;

using ktsu.AppDataStorage;
using ktsu.ImageDescriber.Verbs;
using ktsu.Semantics.Paths;
using ktsu.Semantics.Strings;

[TestClass]
public class ScanTests
{
	[TestMethod]
	public void SanitizeFileNameTrimsWhitespaceAndQuotes()
	{
		FileName result = Scan.SanitizeFileName("  \"sunset-photo\"  ", ".jpg".As<FileExtension>());

		Assert.AreEqual("sunset-photo.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameTakesFirstLine()
	{
		FileName result = Scan.SanitizeFileName("first-line\nsecond-line", ".png".As<FileExtension>());

		Assert.AreEqual("first-line.png", result.WeakString);
	}

	[TestMethod]
	[DataRow("Here is a suggested filename:\n\nsunset-over-the-lake", "sunset-over-the-lake.jpg")]
	[DataRow("Here's a short, descriptive filename for the image:\n\n`sunset-over-the-lake`", "sunset-over-the-lake.jpg")]
	[DataRow("**Here is the filename:**\nsunset-over-the-lake", "sunset-over-the-lake.jpg")]
	[DataRow("Here is a suggested filename:\n```\nsunset-over-the-lake\n```", "sunset-over-the-lake.jpg")]
	[DataRow("**Filename:** `sunset-beach`", "sunset-beach.jpg")]
	[DataRow("Suggested filename: sunset-beach", "sunset-beach.jpg")]
	[DataRow("_Filename_: sunset-beach", "sunset-beach.jpg")]
	[DataRow("# sunset-beach", "sunset-beach.jpg")]
	[DataRow("- sunset-beach", "sunset-beach.jpg")]
	[DataRow("1. sunset-beach", "sunset-beach.jpg")]
	[DataRow("Here is a suggested filename for this image.\nsunset-beach", "sunset-beach.jpg")]
	[DataRow("Sure! Here's a filename.\n\n`sunset-beach`", "sunset-beach.jpg")]
	[DataRow("Sure!\nsunset-beach", "sunset-beach.jpg")]
	[DataRow("**Here you go!**\n\n```\nsunset-beach\n```", "sunset-beach.jpg")]
	public void SanitizeFileNameSkipsALeadInAndStripsALabelOrMarkdownMarker(string raw, string expected)
	{
		FileName result = Scan.SanitizeFileName(raw, ".jpg".As<FileExtension>());

		Assert.AreEqual(expected, result.WeakString);
	}

	[TestMethod]
	[DataRow("sunset-at-5:30pm", "sunset-at-5-30pm.jpg")]
	[DataRow("Filename:", "Filename.jpg")]
	[DataRow("**sunset-beach**", "sunset-beach.jpg")]
	[DataRow("st.-louis-arch", "st.-louis-arch.jpg")]
	[DataRow("A sunset over the beach.", "A sunset over the beach.jpg")]
	[DataRow("A sunset over the beach.\nIt shows the sea at dusk.", "A sunset over the beach.jpg")]
	[DataRow("sunset-beach.\nThis name describes the scene.", "sunset-beach.jpg")]
	public void SanitizeFileNameKeepsANameThatOnlyLooksLikeALabelOrLeadIn(string raw, string expected)
	{
		FileName result = Scan.SanitizeFileName(raw, ".jpg".As<FileExtension>());

		Assert.AreEqual(expected, result.WeakString);
	}

	[TestMethod]
	[DataRow("photo-(1)", "photo-(1).jpg")]
	[DataRow("(left)-and-(right)", "(left)-and-(right).jpg")]
	[DataRow("[draft]-sunset", "[draft]-sunset.jpg")]
	public void SanitizeFileNameKeepsBracketsThatDoNotEncloseTheWholeName(string raw, string expected)
	{
		FileName result = Scan.SanitizeFileName(raw, ".jpg".As<FileExtension>());

		Assert.AreEqual(expected, result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameStripsExistingExtension()
	{
		FileName result = Scan.SanitizeFileName("photo.png", ".jpg".As<FileExtension>());

		Assert.AreEqual("photo.jpg", result.WeakString);
	}

	[TestMethod]
	[DataRow("sunset-beach.tiff")]
	[DataRow("sunset-beach.TIF")]
	public void SanitizeFileNameStripsATiffExtensionThoughScansSkipTiff(string raw)
	{
		// TIFF moved out of the scannable extensions in #234, which left ".tiff" on the name and gave
		// "sunset-beach.tiff.jpg"
		FileName result = Scan.SanitizeFileName(raw, ".jpg".As<FileExtension>());

		Assert.AreEqual("sunset-beach.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameCollapsesMultipleHyphens()
	{
		FileName result = Scan.SanitizeFileName("a---b----c", ".jpg".As<FileExtension>());

		Assert.AreEqual("a-b-c.jpg", result.WeakString);
	}

	[TestMethod]
	[DataRow("Filename (no extension): sunset-beach", "sunset-beach.jpg")]
	[DataRow("Filename (without extension): sunset-beach", "sunset-beach.jpg")]
	[DataRow("Option 1: sunset-beach", "sunset-beach.jpg")]
	[DataRow("**Option 2:** `sunset-beach`", "sunset-beach.jpg")]
	public void SanitizeFileNameStripsALabelHoldingDigitsOrParentheses(string raw, string expected)
	{
		FileName result = Scan.SanitizeFileName(raw, ".jpg".As<FileExtension>());

		Assert.AreEqual(expected, result.WeakString);
	}

	[TestMethod]
	[DataRow("Sure! Here's a suggested filename: sunset-beach")]
	[DataRow("Here is a suggested filename for this image: sunset-beach")]
	[DataRow("Based on the description, a suitable filename would be: sunset-beach")]
	[DataRow("Sure. Filename: sunset-beach")]
	[DataRow("**Sure! Here's a suggested filename:** `sunset-beach`")]
	public void SanitizeFileNameStripsAProseLeadInOnTheNameLine(string raw)
	{
		FileName result = Scan.SanitizeFileName(raw, ".jpg".As<FileExtension>());

		Assert.AreEqual("sunset-beach.jpg", result.WeakString);
	}

	[TestMethod]
	[DataRow("st.-louis-arch: day 2", "st.-louis-arch- day 2.jpg")]
	public void SanitizeFileNameKeepsANameWhoseDotIsNotASentenceEnd(string raw, string expected)
	{
		FileName result = Scan.SanitizeFileName(raw, ".jpg".As<FileExtension>());

		Assert.AreEqual(expected, result.WeakString);
	}

	[TestMethod]
	[DataRow("sunset-at-5:30pm-(day-2)", "sunset-at-5-30pm-(day-2).jpg")]
	[DataRow("Option 1:", "Option 1.jpg")]
	public void SanitizeFileNameKeepsANameThatOnlyLooksLikeALabelWithDigitsOrParentheses(string raw, string expected)
	{
		FileName result = Scan.SanitizeFileName(raw, ".jpg".As<FileExtension>());

		Assert.AreEqual(expected, result.WeakString);
	}

	[TestMethod]
	[DataRow("**sunset-beach.jpg**", ".jpg", "sunset-beach.jpg")]
	[DataRow("sunset-beach.jpg?", ".jpg", "sunset-beach.jpg")]
	[DataRow("`sunset-beach.png`.", ".png", "sunset-beach.png")]
	[DataRow("_sunset-beach.jpg_", ".jpg", "sunset-beach.jpg")]
	[DataRow("\"**sunset-beach.jpg**\".", ".jpg", "sunset-beach.jpg")]
	[DataRow("Suggested filename: **sunset-beach.png**", ".png", "sunset-beach.png")]
	[DataRow("\u201Csunset-beach.jpg\u201D", ".jpg", "sunset-beach.jpg")]
	[DataRow("\u201Csunset-beach\u201D", ".jpg", "sunset-beach.jpg")]
	[DataRow("\u2018sunset-beach\u2019", ".jpg", "sunset-beach.jpg")]
	[DataRow("\u00ABsunset-beach.jpg\u00BB", ".jpg", "sunset-beach.jpg")]
	[DataRow("(sunset-beach.jpg)", ".jpg", "sunset-beach.jpg")]
	[DataRow("[sunset-beach]", ".jpg", "sunset-beach.jpg")]
	[DataRow("sunset-beach.jpg,", ".jpg", "sunset-beach.jpg")]
	[DataRow("sunset-beach;", ".jpg", "sunset-beach.jpg")]
	[DataRow("\u300Csunset-beach\u300D", ".jpg", "sunset-beach.jpg")]
	[DataRow("\u201C(sunset-beach.jpg)\u201D.", ".jpg", "sunset-beach.jpg")]
	[DataRow("`sunset-beach`.jpg", ".jpg", "sunset-beach.jpg")]
	[DataRow("'sunset-beach'.jpg", ".jpg", "sunset-beach.jpg")]
	[DataRow("Filename: `sunset-beach`.png", ".jpg", "sunset-beach.jpg")]
	[DataRow("`sunset-beach`", ".jpg", "sunset-beach.jpg")]
	[DataRow("\u201Csunset-beach\u201D.jpg", ".jpg", "sunset-beach.jpg")]
	public void SanitizeFileNameStripsAnExtensionWrappedInFormattingOrPunctuation(string raw, string extension, string expected)
	{
		// The extension used to be checked before the wrapping was removed, so "sunset-beach.jpg**"
		// had no recognisable extension, lost its "**" later, and had ".jpg" appended a second time.
		// Wrapping can also sit inside the extension ("`sunset-beach`.jpg"), where only the trim after
		// the extension is cut can reach its closing mark
		FileName result = Scan.SanitizeFileName(raw, extension.As<FileExtension>());

		Assert.AreEqual(expected, result.WeakString);
	}

	[TestMethod]
	[DataRow("1/2-price-sale.jpg", "1-2-price-sale.jpg")]
	[DataRow("before/after-comparison.jpg", "before-after-comparison.jpg")]
	[DataRow("before/after-comparison", "before-after-comparison.jpg")]
	[DataRow("before\\after-comparison.jpg", "before-after-comparison.jpg")]
	public void SanitizeFileNameKeepsEveryWordAroundASlash(string raw, string expected)
	{
		// Path.GetFileNameWithoutExtension read the slash as a directory separator and dropped the
		// words before it, on Windows for a backslash too, but only when the answer had an extension
		FileName result = Scan.SanitizeFileName(raw, ".jpg".As<FileExtension>());

		Assert.AreEqual(expected, result.WeakString);
	}

	[TestMethod]
	public void ValidateArgsKeepsAnExplicitDotPathWithoutPrompting()
	{
		Scan scan = new() { PathString = "." };

		(bool valid, string output) = ValidateWithInput(scan, string.Empty);

		Assert.IsTrue(valid, output);
		Assert.IsFalse(output.Contains("Enter the path", StringComparison.Ordinal), "An explicit -p . should not prompt.");
		Assert.AreEqual(".", scan.PathString);
		Assert.AreEqual(Path.GetFullPath("."), scan.Path.WeakString.TrimEnd(Path.DirectorySeparatorChar));
	}

	[TestMethod]
	public void ValidateArgsPromptsWhenNoPathWasGiven()
	{
		Scan scan = new();
		string folder = Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar);

		(bool valid, string output) = ValidateWithInput(scan, folder + "\n");

		Assert.IsTrue(valid, output);
		StringAssert.Contains(output, "Enter the path");
		Assert.AreEqual(folder, scan.PathString);
	}

	[TestMethod]
	public void ValidateArgsRejectsAFileWithoutThrowing()
	{
		string file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.jpg");
		File.WriteAllBytes(file, [0xFF, 0xD8]);
		try
		{
			Scan scan = new() { PathString = file };

			(bool valid, string output) = ValidateWithInput(scan, string.Empty);

			Assert.IsFalse(valid, output);
			StringAssert.Contains(output, "Not a directory");
		}
		finally
		{
			File.Delete(file);
		}
	}

	[TestMethod]
	public void ValidateArgsRejectsAMissingDirectory()
	{
		Scan scan = new() { PathString = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()) };

		(bool valid, string output) = ValidateWithInput(scan, string.Empty);

		Assert.IsFalse(valid, output);
		StringAssert.Contains(output, "Directory not found");
	}

	[TestMethod]
	public void RunMarksAFilePathAsFailed()
	{
		string file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.jpg");
		File.WriteAllBytes(file, [0xFF, 0xD8]);
		TextWriter originalOut = Console.Out;
		using StringWriter output = new();
		Console.SetOut(output);
		try
		{
			Scan scan = new() { PathString = file };

			scan.Run();

			Assert.IsTrue(scan.Failed, output.ToString());
			StringAssert.Contains(output.ToString(), "Not a directory");
		}
		finally
		{
			Console.SetOut(originalOut);
			File.Delete(file);
		}
	}

	private static (bool Valid, string Output) ValidateWithInput(Scan scan, string input)
	{
		TextReader originalIn = Console.In;
		TextWriter originalOut = Console.Out;
		using StringReader reader = new(input);
		using StringWriter output = new();
		Console.SetIn(reader);
		Console.SetOut(output);
		try
		{
			return (scan.ValidateArgs(), output.ToString());
		}
		finally
		{
			Console.SetIn(originalIn);
			Console.SetOut(originalOut);
		}
	}

	[TestMethod]
	public void SanitizeFileNameCapsALongSentenceAtAWordBoundary()
	{
		string sentence = string.Join(' ', Enumerable.Repeat("a sunset over the ocean with gentle waves", 8));

		FileName result = Scan.SanitizeFileName(sentence, ".jpg".As<FileExtension>());

		string stem = result.WeakString[..^".jpg".Length];
		Assert.IsLessThanOrEqualTo(Scan.MaxStemBytes, Encoding.UTF8.GetByteCount(stem), result.WeakString);
		Assert.IsTrue(sentence.StartsWith(stem, StringComparison.Ordinal), result.WeakString);
		Assert.AreEqual(' ', sentence[stem.Length], "The cap should cut back to a whole word.");
		Assert.IsFalse(stem.EndsWith('-') || stem.EndsWith('.'), result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameCapsAMultibyteNameInUtf8Bytes()
	{
		string answer = string.Concat(Enumerable.Repeat("夕焼けの海🌅", 60));

		FileName result = Scan.SanitizeFileName(answer, ".png".As<FileExtension>());

		Assert.IsLessThanOrEqualTo(255, Encoding.UTF8.GetByteCount(result.WeakString), result.WeakString);
		Assert.IsTrue(result.WeakString.EndsWith(".png", StringComparison.Ordinal), result.WeakString);
		Assert.IsFalse(char.IsHighSurrogate(result.WeakString[^5]), "The cap must not split a surrogate pair.");
	}

	[TestMethod]
	public void SanitizeFileNameCapsAHyphenatedNameAtAHyphen()
	{
		string answer = string.Join('-', Enumerable.Repeat("sunset-over-the-ocean", 12));

		FileName result = Scan.SanitizeFileName(answer, ".jpg".As<FileExtension>());

		string stem = result.WeakString[..^".jpg".Length];
		Assert.IsLessThanOrEqualTo(Scan.MaxStemBytes, stem.Length, result.WeakString);
		Assert.AreEqual('-', answer[stem.Length], "The cap should cut back to a whole word.");
	}

	[TestMethod]
	public void SanitizeFileNameKeepsANameUnderTheCap()
	{
		FileName result = Scan.SanitizeFileName("golden-retriever-on-a-beach", ".jpg".As<FileExtension>());

		Assert.AreEqual("golden-retriever-on-a-beach.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameReturnsUnnamedForEmpty()
	{
		FileName result = Scan.SanitizeFileName("", ".jpg".As<FileExtension>());

		Assert.AreEqual("unnamed.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameReturnsUnnamedForWhitespace()
	{
		FileName result = Scan.SanitizeFileName("   ", ".jpg".As<FileExtension>());

		Assert.AreEqual("unnamed.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameTrimsBackticks()
	{
		FileName result = Scan.SanitizeFileName("`my-photo`", ".png".As<FileExtension>());

		Assert.AreEqual("my-photo.png", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameTrimsLeadingTrailingHyphens()
	{
		FileName result = Scan.SanitizeFileName("-leading-trailing-", ".jpg".As<FileExtension>());

		Assert.AreEqual("leading-trailing.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameHandlesSimpleName()
	{
		FileName result = Scan.SanitizeFileName("sunset-over-ocean", ".webp".As<FileExtension>());

		Assert.AreEqual("sunset-over-ocean.webp", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameReplacesCharactersWindowsRejectsOnEveryPlatform()
	{
		// Path.GetInvalidFileNameChars() is only "\0" and "/" on Linux and macOS, so this used to
		// come back unchanged there and produce a name Windows cannot hold
		FileName result = Scan.SanitizeFileName("sunset at 5:30pm? <draft>", ".jpg".As<FileExtension>());

		Assert.AreEqual("sunset at 5-30pm- -draft.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameReplacesEveryWindowsReservedCharacterAndControlCharacter()
	{
		FileName result = Scan.SanitizeFileName("a<b>c:d\"e|f?g*h\\i\tj\u0001k", ".jpg".As<FileExtension>());

		Assert.AreEqual("a-b-c-d-e-f-g-h-i-j-k.jpg", result.WeakString);
	}

	[TestMethod]
	[DataRow("con")]
	[DataRow("NUL")]
	[DataRow("Com1")]
	[DataRow("lpt9")]
	public void SanitizeFileNameAvoidsWindowsDeviceNames(string suggestion)
	{
		FileName result = Scan.SanitizeFileName(suggestion, ".jpg".As<FileExtension>());

		Assert.AreEqual($"{suggestion}-image.jpg", result.WeakString);
	}

	[TestMethod]
	[DataRow("com0")]
	[DataRow("LPT0")]
	[DataRow("COM\u00B9")]
	[DataRow("lpt\u00B3")]
	public void SanitizeFileNameAvoidsTheNewerWindowsDeviceNames(string suggestion)
	{
		FileName result = Scan.SanitizeFileName(suggestion, ".jpg".As<FileExtension>());

		Assert.AreEqual($"{suggestion}-image.jpg", result.WeakString);
	}

	[TestMethod]
	[DataRow("aux.cable", "aux-image.cable.jpg")]
	[DataRow("NUL.backup", "NUL-image.backup.jpg")]
	[DataRow("con.struction-site", "con-image.struction-site.jpg")]
	[DataRow("com1.port.diagram", "com1-image.port.diagram.jpg")]
	[DataRow("aux .cable", "aux-image .cable.jpg")]
	public void SanitizeFileNameAvoidsADeviceNameBeforeTheFirstDot(string suggestion, string expected)
	{
		// Windows treats "aux.cable.jpg" as the AUX device, so a renamed file with that name fails
		FileName result = Scan.SanitizeFileName(suggestion, ".jpg".As<FileExtension>());

		Assert.AreEqual(expected, result.WeakString);
	}

	[TestMethod]
	[DataRow("auxiliary.cable", "auxiliary.cable.jpg")]
	[DataRow("st.-louis-arch", "st.-louis-arch.jpg")]
	[DataRow("cable.aux", "cable.aux.jpg")]
	public void SanitizeFileNameKeepsDotsWhenTheFirstSegmentIsNotADeviceName(string suggestion, string expected)
	{
		FileName result = Scan.SanitizeFileName(suggestion, ".jpg".As<FileExtension>());

		Assert.AreEqual(expected, result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameKeepsNamesThatOnlyStartWithADeviceName()
	{
		FileName result = Scan.SanitizeFileName("console-on-desk", ".jpg".As<FileExtension>());

		Assert.AreEqual("console-on-desk.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameTakesNameFromInsideCodeFence()
	{
		FileName result = Scan.SanitizeFileName("```\nsunset-over-lake\n```", ".jpg".As<FileExtension>());

		Assert.AreEqual("sunset-over-lake.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameTakesNameFromInsideCodeFenceWithLanguage()
	{
		FileName result = Scan.SanitizeFileName("```text\r\nsunset-over-lake\r\n```", ".jpg".As<FileExtension>());

		Assert.AreEqual("sunset-over-lake.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameTakesNameFromInlineCodeFence()
	{
		FileName result = Scan.SanitizeFileName("```sunset-over-lake```", ".jpg".As<FileExtension>());

		Assert.AreEqual("sunset-over-lake.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameSkipsLeadingBlankLines()
	{
		FileName result = Scan.SanitizeFileName("\nsunset-over-lake\n", ".jpg".As<FileExtension>());

		Assert.AreEqual("sunset-over-lake.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameKeepsDotFollowedByText()
	{
		FileName result = Scan.SanitizeFileName("st.-louis-arch-at-dusk", ".jpg".As<FileExtension>());

		Assert.AreEqual("st.-louis-arch-at-dusk.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameKeepsDotInTime()
	{
		FileName result = Scan.SanitizeFileName("sunset-at-5.30pm", ".jpg".As<FileExtension>());

		Assert.AreEqual("sunset-at-5.30pm.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameStripsUpperCaseImageExtension()
	{
		FileName result = Scan.SanitizeFileName("photo.JPEG", ".png".As<FileExtension>());

		Assert.AreEqual("photo.png", result.WeakString);
	}

	[TestMethod]
	[DataRow("sunset-over-the-lake.", "sunset-over-the-lake.jpg")]
	[DataRow("Sunset over the lake.", "Sunset over the lake.jpg")]
	[DataRow("sunset-over-the-lake. ", "sunset-over-the-lake.jpg")]
	[DataRow("\"sunset-over-the-lake.\"", "sunset-over-the-lake.jpg")]
	public void SanitizeFileNameDropsTrailingPeriod(string suggestion, string expected)
	{
		FileName result = Scan.SanitizeFileName(suggestion, ".jpg".As<FileExtension>());

		Assert.AreEqual(expected, result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameStripsImageExtensionFollowedByPeriod()
	{
		FileName result = Scan.SanitizeFileName("photo.jpg.", ".png".As<FileExtension>());

		Assert.AreEqual("photo.png", result.WeakString);
	}

	[TestMethod]
	[DataRow("...")]
	[DataRow(". . .")]
	[DataRow("-.-")]
	public void SanitizeFileNameReturnsUnnamedForOnlyPeriods(string suggestion)
	{
		FileName result = Scan.SanitizeFileName(suggestion, ".jpg".As<FileExtension>());

		Assert.AreEqual("unnamed.jpg", result.WeakString);
	}

	[TestMethod]
	public void SanitizeFileNameDropsPeriodLeftBeforeTrimmedHyphen()
	{
		FileName result = Scan.SanitizeFileName("sunset.-", ".jpg".As<FileExtension>());

		Assert.AreEqual("sunset.jpg", result.WeakString);
	}

	[TestMethod]
	public void HashFilesSkipsFilesThatCannotBeRead()
	{
		string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		Directory.CreateDirectory(tempDir);

		try
		{
			AbsoluteFilePath real = Path.Combine(tempDir, "real.jpg").As<AbsoluteFilePath>();
			AbsoluteFilePath missing = Path.Combine(tempDir, "broken.jpg").As<AbsoluteFilePath>();
			File.WriteAllBytes(real.WeakString, [0xFF, 0xD8]);

			Dictionary<AbsoluteFilePath, string> hashes = ImageHasher.HashFiles([real, missing]);

			Assert.HasCount(1, hashes);
			Assert.IsTrue(hashes.ContainsKey(real));
		}
		finally
		{
			Directory.Delete(tempDir, true);
		}
	}

	[TestMethod]
	public void HashFilesReportsFilesThatCannotBeRead()
	{
		string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		Directory.CreateDirectory(tempDir);

		try
		{
			AbsoluteFilePath real = Path.Combine(tempDir, "real.jpg").As<AbsoluteFilePath>();
			AbsoluteFilePath missing = Path.Combine(tempDir, "broken.jpg").As<AbsoluteFilePath>();
			File.WriteAllBytes(real.WeakString, [0xFF, 0xD8]);

			_ = ImageHasher.HashFiles([real, missing], out IReadOnlyList<string> failures);

			Assert.HasCount(1, failures);
			Assert.StartsWith($"{missing}: ", failures[0]);
		}
		finally
		{
			Directory.Delete(tempDir, true);
		}
	}

	[TestMethod]
	public void ScanFailsAndNamesAnImageThatCannotBeHashed()
	{
		string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		Directory.CreateDirectory(tempDir);
		string unreadable = Path.Combine(tempDir, "locked.jpg");
		FileStream? exclusive = null;
		try
		{
			// Windows refuses to open a file another handle holds with FileShare.None. Elsewhere that
			// doesn't stop a read, so use a dangling link, which is listed but can't be opened.
			if (OperatingSystem.IsWindows())
			{
				exclusive = new FileStream(unreadable, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
			}
			else
			{
				File.CreateSymbolicLink(unreadable, Path.Combine(tempDir, "gone.jpg"));
			}

			(bool failed, string text) = RunScanWithKnownImage(tempDir);

			Assert.IsTrue(failed, text);
			Assert.Contains("Failed to hash 1 image(s):", text);
			Assert.Contains($"  {unreadable}: ", text);
			Assert.Contains("Scan complete.", text);
		}
		finally
		{
			exclusive?.Dispose();
			Directory.Delete(tempDir, true);
		}
	}

	[TestMethod]
	public void ScanSucceedsWhenEveryImageHashes()
	{
		string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		Directory.CreateDirectory(tempDir);
		try
		{
			(bool failed, string text) = RunScanWithKnownImage(tempDir);

			Assert.IsFalse(failed, text);
			Assert.DoesNotContain("Failed to", text);
		}
		finally
		{
			Directory.Delete(tempDir, true);
		}
	}

	/// <summary>
	/// Runs Scan over <paramref name="tempDir"/> after adding known.jpg, which the store already
	/// describes at that path, so the run neither calls the model for it nor saves the real app data.
	/// </summary>
	private static (bool Failed, string Output) RunScanWithKnownImage(string tempDir)
	{
		AbsoluteFilePath known = Path.Combine(tempDir, "known.jpg").As<AbsoluteFilePath>();
		File.WriteAllBytes(known.WeakString, [0xFF, 0xD8]);
		string hash = ImageHasher.ComputeHash(known);

		PersistentState originalSettings = Program.Settings;
		TextWriter originalOut = Console.Out;
		using HttpListener listener = StartFakeOllama(out string endpoint);
		using StringWriter output = new();
		try
		{
			Program.Settings = new PersistentState();
			Program.Settings.Descriptions[hash] = new ImageDescription { Hash = hash, KnownPaths = [known], Description = "known" };
			Console.SetOut(output);

			Scan scan = new() { PathString = tempDir, EndpointString = endpoint, ModelString = "test-model" };
			scan.Run(scan);
			return (scan.Failed, output.ToString());
		}
		finally
		{
			Console.SetOut(originalOut);
			Program.Settings = originalSettings;
			listener.Stop();
		}
	}

	[TestMethod]
	public void DescribeImagesContinuesPastPerImageFailures()
	{
		string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		Directory.CreateDirectory(tempDir);

		using HttpListener listener = StartFakeOllama(out string endpoint);
		try
		{
			AbsoluteFilePath good = Path.Combine(tempDir, "good.jpg").As<AbsoluteFilePath>();
			AbsoluteFilePath bad = Path.Combine(tempDir, "bad.jpg").As<AbsoluteFilePath>();
			AbsoluteFilePath gone = Path.Combine(tempDir, "gone.jpg").As<AbsoluteFilePath>();
			File.WriteAllBytes(good.WeakString, [0xFF, 0xD8]);
			File.WriteAllBytes(bad.WeakString, [0xFF, 0xD8]);

			Dictionary<string, List<AbsoluteFilePath>> newHashPaths = new()
			{
				["good"] = [good],
				["bad"] = [bad],
				["gone"] = [gone],
			};
			ConcurrentBag<ImageDescription> stored = [];

			IReadOnlyList<string> failures = Scan.DescribeImages(
				newHashPaths,
				endpoint.As<OllamaEndpoint>(),
				"test-model".As<OllamaModelName>(),
				"Describe.",
				"Name it.",
				maxConcurrency: 1,
				stored.Add);

			Assert.HasCount(1, stored);
			Assert.AreEqual("good", stored.Single().Hash);
			Assert.AreEqual("a dog on a beach", stored.Single().Description);
			Assert.HasCount(2, failures);
			Assert.Contains(f => f.Contains("bad.jpg", StringComparison.Ordinal) && f.Contains(nameof(JsonException), StringComparison.Ordinal), failures);
			Assert.Contains(f => f.Contains("gone.jpg", StringComparison.Ordinal), failures);
		}
		finally
		{
			listener.Stop();
			Directory.Delete(tempDir, true);
		}
	}

	[TestMethod]
	public void DescribeImagesReportsAnEmptyOrTruncatedAnswerAndStoresNothingForIt()
	{
		string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		Directory.CreateDirectory(tempDir);

		using HttpListener listener = StartFakeOllama(out string endpoint);
		try
		{
			AbsoluteFilePath good = Path.Combine(tempDir, "good.jpg").As<AbsoluteFilePath>();
			AbsoluteFilePath empty = Path.Combine(tempDir, "empty.jpg").As<AbsoluteFilePath>();
			AbsoluteFilePath cut = Path.Combine(tempDir, "cut.jpg").As<AbsoluteFilePath>();
			foreach (AbsoluteFilePath image in new[] { good, empty, cut })
			{
				File.WriteAllBytes(image.WeakString, [0xFF, 0xD8]);
			}

			Dictionary<string, List<AbsoluteFilePath>> newHashPaths = new()
			{
				["good"] = [good],
				["empty"] = [empty],
				["cut"] = [cut],
			};
			ConcurrentBag<ImageDescription> stored = [];

			IReadOnlyList<string> failures = Scan.DescribeImages(
				newHashPaths,
				endpoint.As<OllamaEndpoint>(),
				"test-model".As<OllamaModelName>(),
				"Describe.",
				"Name it.",
				maxConcurrency: 1,
				stored.Add);

			// Nothing is stored for the empty or cut-off answer, so the next scan describes those images again
			Assert.HasCount(1, stored);
			Assert.AreEqual("good", stored.Single().Hash);
			Assert.HasCount(2, failures);
			Assert.Contains(f => f.Contains("empty.jpg", StringComparison.Ordinal) && f.Contains("empty response", StringComparison.Ordinal), failures);
			Assert.Contains(f => f.Contains("cut.jpg", StringComparison.Ordinal) && f.Contains("done_reason: length", StringComparison.Ordinal), failures);
		}
		finally
		{
			listener.Stop();
			Directory.Delete(tempDir, true);
		}
	}

	[TestMethod]
	public void DescribeImagesReportsAnOversizedImageAndContinues()
	{
		string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		Directory.CreateDirectory(tempDir);

		using HttpListener listener = StartFakeOllama(out string endpoint);
		try
		{
			AbsoluteFilePath huge = Path.Combine(tempDir, "huge.tif").As<AbsoluteFilePath>();
			AbsoluteFilePath small = Path.Combine(tempDir, "small.png").As<AbsoluteFilePath>();
			using (FileStream stream = File.Create(huge.WeakString))
			{
				// Sparse where the file system allows it, so the test does not write the bytes.
				stream.SetLength(OllamaClient.MaxImageBytes + 1);
			}

			File.WriteAllBytes(small.WeakString, [0x89, 0x50]);

			Dictionary<string, List<AbsoluteFilePath>> newHashPaths = new()
			{
				["huge"] = [huge],
				["small"] = [small],
			};
			ConcurrentBag<ImageDescription> stored = [];

			IReadOnlyList<string> failures = Scan.DescribeImages(
				newHashPaths,
				endpoint.As<OllamaEndpoint>(),
				"test-model".As<OllamaModelName>(),
				"Describe.",
				"Name it.",
				maxConcurrency: 1,
				stored.Add);

			Assert.HasCount(1, stored);
			Assert.AreEqual("small", stored.Single().Hash);
			Assert.HasCount(1, failures);
			Assert.Contains("huge.tif", failures[0]);
			Assert.Contains(nameof(InvalidDataException), failures[0]);
		}
		finally
		{
			listener.Stop();
			Directory.Delete(tempDir, true);
		}
	}

	[TestMethod]
	public void ScanReportsFailedImagesAndCompletes()
	{
		string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		Directory.CreateDirectory(tempDir);
		PersistentState originalSettings = Program.Settings;
		TextWriter originalOut = Console.Out;

		using HttpListener listener = StartFakeOllama(out string endpoint);
		using StringWriter output = new();
		try
		{
			// Every image fails, so nothing is described and nothing is saved to the real app data.
			File.WriteAllBytes(Path.Combine(tempDir, "bad.jpg"), [0xFF, 0xD8]);
			Program.Settings = new PersistentState();
			Console.SetOut(output);

			Scan scan = new() { PathString = tempDir, EndpointString = endpoint, ModelString = "test-model" };
			scan.Run(scan);
		}
		finally
		{
			Console.SetOut(originalOut);
			Program.Settings = originalSettings;
			listener.Stop();
			Directory.Delete(tempDir, true);
		}

		string text = output.ToString();
		Assert.Contains("Failed to describe 1 image(s):", text);
		Assert.Contains("bad.jpg: JsonException", text);
		Assert.Contains("Scan complete.", text);
	}

	[TestMethod]
	public void ScanReportsAnInvalidEndpointInsteadOfCrashing()
	{
		PersistentState originalSettings = Program.Settings;
		TextWriter originalOut = Console.Out;
		using StringWriter output = new();
		try
		{
			Program.Settings = new PersistentState();
			Console.SetOut(output);

			Scan scan = new() { PathString = Path.GetTempPath(), EndpointString = "not a url", ModelString = "test-model" };
			scan.Run(scan);
		}
		finally
		{
			Console.SetOut(originalOut);
			Program.Settings = originalSettings;
		}

		Assert.Contains("Error: Invalid Ollama endpoint \"not a url\"", output.ToString());
	}

	private const string MissingModel = "missing-model";

	[TestMethod]
	public void ScanStopsBeforeHashingWithAPullHintWhenTheModelIsNotInstalled()
	{
		string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		Directory.CreateDirectory(tempDir);
		PersistentState originalSettings = Program.Settings;
		TextWriter originalOut = Console.Out;

		using HttpListener listener = StartFakeOllama(out string endpoint);
		using StringWriter output = new();
		bool failed;
		try
		{
			File.WriteAllBytes(Path.Combine(tempDir, "photo.jpg"), [0xFF, 0xD8]);
			Program.Settings = new PersistentState();
			Console.SetOut(output);

			Scan scan = new() { PathString = tempDir, EndpointString = endpoint, ModelString = MissingModel };
			scan.Run(scan);
			failed = scan.Failed;
		}
		finally
		{
			Console.SetOut(originalOut);
			Program.Settings = originalSettings;
			listener.Stop();
			Directory.Delete(tempDir, true);
		}

		string text = output.ToString();
		Assert.IsTrue(failed);
		Assert.Contains($"Error: Model '{MissingModel}' is not installed in Ollama at {endpoint}. Run: ollama pull {MissingModel}", text);
		Assert.DoesNotContain("Hashing image files", text);
	}

	[TestMethod]
	public async Task AFailedRequestReportsOllamasErrorMessage()
	{
		using HttpListener listener = StartFakeOllama(out string endpoint);
		try
		{
			HttpRequestException ex = await Assert.ThrowsExactlyAsync<HttpRequestException>(() =>
				OllamaClient.GenerateAsync(endpoint.As<OllamaEndpoint>(), MissingModel.As<OllamaModelName>(), "hello")).ConfigureAwait(false);

			Assert.AreEqual(HttpStatusCode.NotFound, ex.StatusCode);
			Assert.Contains($"model \"{MissingModel}\" not found, try pulling it first", ex.Message);
		}
		finally
		{
			listener.Stop();
		}
	}

	[TestMethod]
	public void IsModelInstalledIsTrueForAPulledModel()
	{
		using HttpListener listener = StartFakeOllama(out string endpoint);
		try
		{
			bool? installed = OllamaClient.IsModelInstalledAsync(endpoint.As<OllamaEndpoint>(), "test-model".As<OllamaModelName>()).GetAwaiter().GetResult();

			Assert.IsTrue(installed);
		}
		finally
		{
			listener.Stop();
		}
	}

	/// <summary>
	/// Serves /api/generate like Ollama, except that a request mentioning bad.jpg gets an HTML
	/// page, as a proxy or the wrong service on the endpoint would return, one mentioning
	/// empty.jpg gets a blank answer, and one mentioning cut.jpg gets an answer the token limit
	/// cut off. A request naming the model missing-model gets the 404 Ollama sends for a model
	/// that hasn't been pulled, from /api/show and /api/generate alike.
	/// </summary>
	private static HttpListener StartFakeOllama(out string endpoint)
	{
		using TcpListener portFinder = new(IPAddress.Loopback, 0);
		portFinder.Start();
		int port = ((IPEndPoint)portFinder.LocalEndpoint).Port;
		portFinder.Stop();

		endpoint = $"http://localhost:{port}";
		HttpListener listener = new();
		listener.Prefixes.Add($"{endpoint}/");
		listener.Start();

		_ = Task.Run(async () =>
		{
			while (listener.IsListening)
			{
				HttpListenerContext context;
				try
				{
					context = await listener.GetContextAsync().ConfigureAwait(false);
				}
				catch (HttpListenerException)
				{
					return;
				}
				catch (ObjectDisposedException)
				{
					return;
				}

				using StreamReader reader = new(context.Request.InputStream);
				string body = await reader.ReadToEndAsync().ConfigureAwait(false);
				if (body.Contains(MissingModel, StringComparison.Ordinal))
				{
					context.Response.StatusCode = 404;
					context.Response.ContentType = "application/json";
					byte[] notFound = Encoding.UTF8.GetBytes($"{{\"error\":\"model \\\"{MissingModel}\\\" not found, try pulling it first\"}}");
					await context.Response.OutputStream.WriteAsync(notFound).ConfigureAwait(false);
					context.Response.Close();
					continue;
				}

				bool isBad = body.Contains("bad.jpg", StringComparison.Ordinal);
				context.Response.ContentType = isBad ? "text/html" : "application/json";
				string answer = isBad ? "<html>Not Ollama</html>"
					: body.Contains("empty.jpg", StringComparison.Ordinal) ? "{\"response\":\" \\n\",\"done\":true,\"done_reason\":\"stop\"}"
					: body.Contains("cut.jpg", StringComparison.Ordinal) ? "{\"response\":\"A dog on a\",\"done\":true,\"done_reason\":\"length\"}"
					: "{\"response\":\"a dog on a beach\",\"done\":true,\"done_reason\":\"stop\"}";
				byte[] response = Encoding.UTF8.GetBytes(answer);
				await context.Response.OutputStream.WriteAsync(response).ConfigureAwait(false);
				context.Response.Close();
			}
		});

		return listener;
	}

	private static (int PrunedPaths, int OrphanedRecords) RescanAndPrune(Dictionary<string, ImageDescription> descriptions, string root)
	{
		AbsoluteDirectoryPath rootPath = root.As<AbsoluteDirectoryPath>();
		IReadOnlyList<AbsoluteFilePath> files = ImageScanner.ScanForImages(rootPath);
		Dictionary<AbsoluteFilePath, string> hashes = ImageHasher.HashFiles(files, out _);
		return Scan.PruneStaleKnownPaths(descriptions, rootPath, hashes);
	}

	private static Dictionary<string, ImageDescription> DescribedAt(params string[] files)
	{
		Dictionary<string, ImageDescription> descriptions = [];
		foreach (AbsoluteFilePath path in files.Select(file => file.As<AbsoluteFilePath>()))
		{
			string hash = ImageHasher.ComputeHash(path);
			if (!descriptions.TryGetValue(hash, out ImageDescription? description))
			{
				description = new ImageDescription { Hash = hash, Description = "An image." };
				descriptions[hash] = description;
			}

			description.KnownPaths.Add(path);
		}

		return descriptions;
	}

	private static string NewTempDirectory()
	{
		string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		return dir;
	}

	[TestMethod]
	public void PruneStaleKnownPathsDropsAPathWhoseFileNowHashesToADifferentImage()
	{
		string root = NewTempDirectory();
		try
		{
			string photo = Path.Combine(root, "photo.jpg");
			File.WriteAllBytes(photo, [1, 2, 3]);
			Dictionary<string, ImageDescription> descriptions = DescribedAt(photo);
			string oldHash = descriptions.Keys.Single();

			File.WriteAllBytes(photo, [4, 5, 6]);
			(int pruned, int orphaned) = RescanAndPrune(descriptions, root);

			Assert.AreEqual(1, pruned);
			Assert.AreEqual(1, orphaned);
			Assert.IsEmpty(descriptions[oldHash].KnownPaths);
			Assert.DoesNotContain(photo, descriptions.Values.SelectMany(d => d.KnownPaths).Select(p => p.WeakString), "The edited file must not stay listed under its old hash.");
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	[TestMethod]
	public void PruneStaleKnownPathsDropsADeletedFileButKeepsTheRecordsOtherPaths()
	{
		string root = NewTempDirectory();
		try
		{
			string first = Path.Combine(root, "a.jpg");
			string second = Path.Combine(root, "b.jpg");
			File.WriteAllBytes(first, [1, 2, 3]);
			File.WriteAllBytes(second, [1, 2, 3]);
			Dictionary<string, ImageDescription> descriptions = DescribedAt(first, second);

			File.Delete(first);
			(int pruned, int orphaned) = RescanAndPrune(descriptions, root);

			Assert.AreEqual(1, pruned);
			Assert.AreEqual(0, orphaned);
			Assert.AreSequenceEqual([second.As<AbsoluteFilePath>()], descriptions.Values.Single().KnownPaths);
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	[TestMethod]
	public void PruneStaleKnownPathsLeavesPathsOutsideTheScannedRootAlone()
	{
		string parent = NewTempDirectory();
		try
		{
			string scanned = Path.Combine(parent, "scanned");
			string sibling = Path.Combine(parent, "scanned-other");
			Directory.CreateDirectory(scanned);
			Directory.CreateDirectory(sibling);
			string inSibling = Path.Combine(sibling, "a.jpg");
			string inParent = Path.Combine(parent, "b.jpg");
			File.WriteAllBytes(inSibling, [1, 2, 3]);
			File.WriteAllBytes(inParent, [7, 8, 9]);
			Dictionary<string, ImageDescription> descriptions = DescribedAt(inSibling, inParent);

			// Both files are deleted, and the other edited, but neither is under the scanned folder.
			File.Delete(inSibling);
			File.WriteAllBytes(inParent, [0]);
			(int pruned, _) = RescanAndPrune(descriptions, scanned);

			Assert.AreEqual(0, pruned);
			Assert.AreEqual(2, descriptions.Values.Sum(d => d.KnownPaths.Count));
		}
		finally
		{
			Directory.Delete(parent, recursive: true);
		}
	}

	[TestMethod]
	public void PruneStaleKnownPathsKeepsAnExistingFileThisScanDidNotHash()
	{
		string root = NewTempDirectory();
		try
		{
			string photo = Path.Combine(root, "photo.jpg");
			File.WriteAllBytes(photo, [1, 2, 3]);
			Dictionary<string, ImageDescription> descriptions = DescribedAt(photo);

			// A hash failure, or a folder the scan couldn't read, leaves the file out of the hashes.
			(int pruned, _) = Scan.PruneStaleKnownPaths(descriptions, root.As<AbsoluteDirectoryPath>(), new Dictionary<AbsoluteFilePath, string>());

			Assert.AreEqual(0, pruned);
			Assert.HasCount(1, descriptions.Values.Single().KnownPaths);
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	[TestMethod]
	public void PruneStaleKnownPathsKeepsAPathBehindAFolderThatBecameUnreadable()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Inconclusive("Unix file modes are used to make the folder unreadable.");
			return;
		}

		string root = NewTempDirectory();
		string lockedDir = Path.Combine(root, "private");
		Directory.CreateDirectory(lockedDir);
		try
		{
			string hidden = Path.Combine(lockedDir, "hidden.jpg");
			string gone = Path.Combine(root, "gone.jpg");
			File.WriteAllBytes(hidden, [1, 2, 3]);
			File.WriteAllBytes(gone, [4, 5, 6]);
			Dictionary<string, ImageDescription> descriptions = DescribedAt(hidden, gone);
			File.Delete(gone);
			File.SetUnixFileMode(lockedDir, UnixFileMode.None);

			try
			{
				_ = Directory.GetFiles(lockedDir);
				Assert.Inconclusive("Running as a user that can read any folder, such as root.");
			}
			catch (UnauthorizedAccessException)
			{
				// The folder is unreadable, as the test needs
			}

			// File.Exists answers false for a file the caller can't reach, which is not proof it was deleted
			(int pruned, _) = RescanAndPrune(descriptions, root);

			Assert.AreEqual(1, pruned);
			Assert.AreSequenceEqual(
				[hidden.As<AbsoluteFilePath>()],
				descriptions.Values.SelectMany(d => d.KnownPaths).ToList());
		}
		finally
		{
			File.SetUnixFileMode(lockedDir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
			Directory.Delete(root, recursive: true);
		}
	}

	[TestMethod]
	public void PruneStaleKnownPathsDropsADeletedFileWhenTheScannedFolderIsAFilesystemRoot()
	{
		// A root such as "/" or "E:\" already ends in a separator, which TrimEndingDirectorySeparator
		// keeps, so the prefix must not gain a second one
		string root = Path.GetPathRoot(Path.GetTempPath())!;
		AbsoluteFilePath gone = Path.Combine(root, $"nonexistent-{Guid.NewGuid():N}", "a.jpg").As<AbsoluteFilePath>();
		ImageDescription description = new() { Hash = "0123", Description = "An image." };
		description.KnownPaths.Add(gone);
		Dictionary<string, ImageDescription> descriptions = new() { [description.Hash] = description };

		(int pruned, int orphaned) = Scan.PruneStaleKnownPaths(descriptions, root.As<AbsoluteDirectoryPath>(), new Dictionary<AbsoluteFilePath, string>());

		Assert.AreEqual(1, pruned);
		Assert.AreEqual(1, orphaned);
		Assert.IsEmpty(description.KnownPaths);
	}

	[TestMethod]
	public void PruneStaleKnownPathsKeepsAnUnchangedFile()
	{
		string root = NewTempDirectory();
		try
		{
			string photo = Path.Combine(root, "sub", "photo.jpg");
			Directory.CreateDirectory(Path.GetDirectoryName(photo)!);
			File.WriteAllBytes(photo, [1, 2, 3]);
			Dictionary<string, ImageDescription> descriptions = DescribedAt(photo);

			(int pruned, _) = RescanAndPrune(descriptions, root + Path.DirectorySeparatorChar);

			Assert.AreEqual(0, pruned);
			Assert.HasCount(1, descriptions.Values.Single().KnownPaths);
		}
		finally
		{
			Directory.Delete(root, recursive: true);
		}
	}

	[TestMethod]
	public void HashImageFilesReturnsNothingForAnEmptyFolder()
	{
		Dictionary<AbsoluteFilePath, string> hashes = Scan.HashImageFiles([], out IReadOnlyList<string> failures);

		Assert.IsEmpty(hashes);
		Assert.IsEmpty(failures);
	}

	[TestMethod]
	public void PruneAndReportStaleKnownPathsSavesAndReportsWhatItRemoved()
	{
		string root = NewTempDirectory();
		PersistentState originalSettings = Program.Settings;
		TextWriter originalOut = Console.Out;
		AppData.ConfigureForTesting(() => new MockFileSystem());
		try
		{
			string photo = Path.Combine(root, "photo.jpg");
			File.WriteAllBytes(photo, [1, 2, 3]);
			Program.Settings = new PersistentState();
			foreach (KeyValuePair<string, ImageDescription> kvp in DescribedAt(photo))
			{
				Program.Settings.Descriptions[kvp.Key] = kvp.Value;
			}

			File.Delete(photo);
			using StringWriter output = new();
			Console.SetOut(output);

			Scan.PruneAndReportStaleKnownPaths(root.As<AbsoluteDirectoryPath>(), new Dictionary<AbsoluteFilePath, string>());

			Assert.IsEmpty(Program.Settings.Descriptions.Values.Single().KnownPaths);
			Assert.Contains("Removed 1 path(s)", output.ToString());
			Assert.Contains("1 description(s) no longer match any known file.", output.ToString());
		}
		finally
		{
			Console.SetOut(originalOut);
			Program.Settings = originalSettings;
			AppData.ResetFileSystem();
			Directory.Delete(root, recursive: true);
		}
	}

	[TestMethod]
	public void PruneAndReportStaleKnownPathsSaysNothingWhenNothingIsStale()
	{
		string root = NewTempDirectory();
		PersistentState originalSettings = Program.Settings;
		TextWriter originalOut = Console.Out;
		try
		{
			Program.Settings = new PersistentState();
			using StringWriter output = new();
			Console.SetOut(output);

			Scan.PruneAndReportStaleKnownPaths(root.As<AbsoluteDirectoryPath>(), new Dictionary<AbsoluteFilePath, string>());

			Assert.AreEqual(string.Empty, output.ToString());
		}
		finally
		{
			Console.SetOut(originalOut);
			Program.Settings = originalSettings;
			Directory.Delete(root, recursive: true);
		}
	}
}
