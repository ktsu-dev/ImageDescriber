// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.ImageDescriber.Tests;

using DustInTheWind.ConsoleTools.Controls;

using ktsu.ImageDescriber.Verbs;
using ktsu.Semantics.Paths;
using ktsu.Semantics.Strings;

[TestClass]
public class MenuTests
{
	[TestMethod]
	public void RunWithoutArgumentsOffersMenuOffWindows()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Inconclusive("Windows uses the interactive ScrollMenu, which needs a real console.");
			return;
		}

		TextReader originalIn = Console.In;
		TextWriter originalOut = Console.Out;
		using StringReader input = new(string.Empty);
		using StringWriter output = new();
		Console.SetIn(input);
		Console.SetOut(output);

		try
		{
			Menu menu = new();
			menu.Run();
		}
		finally
		{
			Console.SetIn(originalIn);
			Console.SetOut(originalOut);
		}

		string text = output.ToString();
		StringAssert.Contains(text, "Scan");
		StringAssert.Contains(text, "Exit");
		Assert.IsFalse(text.Contains("1. Menu", StringComparison.Ordinal), "The menu should not list itself.");
	}

	[TestMethod]
	public void PromptMenuRunsTheChosenItemUntilExit()
	{
		List<string> ran = [];
		(string, Action)[] items =
		[
			("First", () => ran.Add("First")),
			("Second", () => ran.Add("Second")),
		];
		using StringReader input = new("2\n1\n3\n");
		using StringWriter output = new();

		Menu.RunPromptMenu(input, output, items);

		Assert.AreEqual("Second,First", string.Join(",", ran));
		StringAssert.Contains(output.ToString(), "1. First");
		StringAssert.Contains(output.ToString(), "2. Second");
		StringAssert.Contains(output.ToString(), "3. Exit");
	}

	[TestMethod]
	public void PromptMenuRejectsInvalidChoices()
	{
		List<string> ran = [];
		(string, Action)[] items = [("Only", () => ran.Add("Only"))];
		using StringReader input = new("bogus\n0\n3\n-1\n\n2\n");
		using StringWriter output = new();

		Menu.RunPromptMenu(input, output, items);

		Assert.AreEqual(0, ran.Count);
		string[] errors = output.ToString().Split("Enter a number from 1 to 2.");
		Assert.AreEqual(6, errors.Length, "Each of the five invalid lines should be rejected.");
	}

	[TestMethod]
	public void PromptMenuStopsAtEndOfInput()
	{
		List<string> ran = [];
		(string, Action)[] items = [("Only", () => ran.Add("Only"))];
		using StringReader input = new("1\n");
		using StringWriter output = new();

		Menu.RunPromptMenu(input, output, items);

		Assert.AreEqual("Only", string.Join(",", ran));
	}

	[TestMethod]
	public void ScrollMenuExitEndsTheMenuOnTheFirstChoice()
	{
		LoopOnlyRepeater repeater = new();
		(_, DustInTheWind.ConsoleTools.Controls.Menus.MenuItems.LabelMenuItem exitItem) =
			Menu.CreateScrollMenu([typeof(Search)], repeater);

		// The real ScrollMenu needs a Windows console, so a stand-in chooses Exit each time the
		// repeater shows it. The repeater's own loop, which decides whether to show it again, is real.
		ChooseOnDisplay standIn = new(exitItem.Command.Execute);
		repeater.Control = standIn;

		repeater.RunLoop();

		Assert.AreEqual(1, standIn.Displays, "Choosing Exit should end the menu instead of showing it again.");
	}

	/// <summary>
	/// Runs only the repeater's loop. Its Display() first reads Console.CursorLeft, which throws
	/// "The handle is invalid" on Windows when the test host has no console.
	/// </summary>
	private sealed class LoopOnlyRepeater : ControlRepeater
	{
		public void RunLoop() => DoDisplayContent(null!);
	}

	/// <summary>
	/// Replaces the whole display, so it touches no console either.
	/// </summary>
	private sealed class ChooseOnDisplay(Action choose) : BlockControl
	{
		private const int MaxDisplays = 5;

		public int Displays { get; private set; }

		protected override void DoDisplay()
		{
			Displays++;
			if (Displays > MaxDisplays)
			{
				// Without this the repeater would show the menu forever and hang the test run
				throw new InvalidOperationException($"The menu was shown {Displays} times after Exit was chosen.");
			}

			choose();
		}

		protected override void DoDisplayContent(ControlDisplay display) => throw new NotSupportedException();
	}

	[TestMethod]
	public void ExportRunWithoutAnOutputPathAsksForOne()
	{
		string outputFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
		try
		{
			string text = RunWithConsole(new Export(), $"{outputFile}\n");

			Assert.Contains("Enter the output file path", text);
			Assert.IsTrue(File.Exists(outputFile));
			Assert.Contains("A dog on a beach.", File.ReadAllText(outputFile));
		}
		finally
		{
			File.Delete(outputFile);
		}
	}

	[TestMethod]
	[DataRow(".json")]
	[DataRow(".csv")]
	public void ExportToAMissingFolderReportsItAndTheMenuCarriesOn(string extension)
	{
		string missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), $"out{extension}");
		string outputFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}{extension}");
		Action export = Menu.CreateVerbAction(typeof(Export));
		try
		{
			// Two menu runs: the failed write must print an error and leave the session able to export again
			string text = RunWithConsole(export, $"{missing}\n{outputFile}\n");

			Assert.Contains($"Error: cannot write {missing}: ", text);
			Assert.IsFalse(File.Exists(missing));
			Assert.Contains($"Exported 1 description(s) to {outputFile}", text);
			Assert.IsTrue(File.Exists(outputFile));
		}
		finally
		{
			File.Delete(outputFile);
		}
	}

	[TestMethod]
	public void ExportToALockedFileReportsItWithoutThrowing()
	{
		string outputFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.csv");
		Export export = new() { OutputPath = outputFile };
		try
		{
			string text;
			using (new FileStream(outputFile, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
			{
				text = RunWithConsole(export, "\n");
			}

			Assert.IsTrue(export.Failed, text);
			Assert.Contains($"Error: cannot write {outputFile}: ", text);
			Assert.DoesNotContain("Exported", text);
		}
		finally
		{
			File.Delete(outputFile);
		}
	}

	[TestMethod]
	public void ExportToAPathItIsDeniedReportsItWithoutThrowing()
	{
		// Writing to a directory as if it were a file raises UnauthorizedAccessException on every
		// platform, even as root, where a read-only file mode would not stop the write.
		string folder = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
		Directory.CreateDirectory(folder);
		Export export = new() { OutputPath = folder };
		try
		{
			string text = RunWithConsole(export, "\n");

			Assert.IsTrue(export.Failed, text);
			Assert.Contains($"Error: cannot write {folder}: ", text);
		}
		finally
		{
			Directory.Delete(folder);
		}
	}

	[TestMethod]
	public void ExportRunWithAnEmptyAnswerAbortsCleanly()
	{
		string text = RunWithConsole(new Export(), "\n");

		Assert.Contains("No path provided. Aborting.", text);
	}

	[TestMethod]
	public void SearchRunWithoutAQueryAsksForOne()
	{
		string text = RunWithConsole(new Search(), "dog\n");

		Assert.Contains("Enter the search query", text);
		Assert.Contains("Search results for \"dog\": 1 match(es)", text);
	}

	[TestMethod]
	public void MenuItemsAskAgainOnEveryRun()
	{
		Action search = Menu.CreateVerbAction(typeof(Search));

		string text = RunWithConsole(search, "dog\ncat\n");

		Assert.Contains("Search results for \"dog\": 1 match(es)", text);
		Assert.Contains("Search results for \"cat\": 0 match(es)", text);
	}

	[TestMethod]
	[DataRow(typeof(Scan))]
	[DataRow(typeof(Search))]
	[DataRow(typeof(Stats))]
	public void MenuGivesItsPathEndpointAndModelToTheVerbItRuns(Type verbType)
	{
		string folder = Path.TrimEndingDirectorySeparator(Path.GetTempPath());
		Menu menu = new() { PathString = folder, EndpointString = "http://gpu-box:11434", ModelString = "llava:13b" };

		BaseVerb verb = Menu.CreateVerb(verbType, menu);

		Assert.AreEqual(Path.GetFullPath(folder), verb.Path.WeakString);
		Assert.AreEqual("http://gpu-box:11434", verb.Endpoint.WeakString);
		Assert.AreEqual("llava:13b", verb.Model.WeakString);
	}

	[TestMethod]
	public void MenuScanDoesNotAskForAPathGivenWithTheMenu()
	{
		Menu menu = new() { PathString = Path.GetTempPath() };
		Scan scan = (Scan)Menu.CreateVerb(typeof(Scan), menu);
		TextReader originalIn = Console.In;
		TextWriter originalOut = Console.Out;
		using StringReader input = new(string.Empty);
		using StringWriter output = new();
		bool valid;
		try
		{
			Console.SetIn(input);
			Console.SetOut(output);
			valid = scan.ValidateArgs();
		}
		finally
		{
			Console.SetIn(originalIn);
			Console.SetOut(originalOut);
		}

		Assert.IsTrue(valid, output.ToString());
		Assert.DoesNotContain("Enter the path to scan", output.ToString());
	}

	[TestMethod]
	public void ScrollMenuEntriesRunTheVerbWithTheMenuOptions()
	{
		// The Windows scroll menu needs a real console, so its entries are run directly. Scan is given a
		// missing folder through the menu's -p: it reports that folder rather than asking for a path.
		string missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		Menu menu = new() { PathString = missing };

		DustInTheWind.ConsoleTools.Controls.Menus.MenuItems.LabelMenuItem[] items = Menu.CreateMenuItems([typeof(Scan), typeof(Search)], menu);

		Assert.HasCount(2, items);
		StringAssert.StartsWith(items[0].Text, "Scan");
		StringAssert.StartsWith(items[1].Text, "Search");

		string text = RunWithConsole(items[0].Command.Execute, "\n");
		Assert.DoesNotContain("Enter the path to scan", text);
		Assert.Contains(missing, text);
	}

	[TestMethod]
	public void MenuWithoutOptionsLeavesTheVerbToDefaults()
	{
		PersistentState originalSettings = Program.Settings;
		try
		{
			Program.Settings = new PersistentState();
			BaseVerb verb = Menu.CreateVerb(typeof(Search), new Menu());

			Assert.AreEqual(string.Empty, verb.PathString);
			Assert.AreEqual(Program.Settings.OllamaModel, verb.Model);
			Assert.AreEqual(Program.Settings.OllamaEndpoint.WeakString, verb.Endpoint.WeakString);
		}
		finally
		{
			Program.Settings = originalSettings;
		}
	}

	private static string RunWithConsole(BaseVerb verb, string input) => RunWithConsole(verb.Run, input);

	/// <summary>
	/// Runs <paramref name="run"/> as many times as <paramref name="input"/> has lines, against a
	/// database holding one description, with the console redirected.
	/// </summary>
	private static string RunWithConsole(Action run, string input)
	{
		PersistentState originalSettings = Program.Settings;
		TextReader originalIn = Console.In;
		TextWriter originalOut = Console.Out;
		using StringReader reader = new(input);
		using StringWriter output = new();
		try
		{
			Program.Settings = new PersistentState();
			Program.Settings.Descriptions[new string('a', 64)] = new ImageDescription
			{
				Hash = new string('a', 64),
				SuggestedFileName = "dog-on-beach.jpg".As<FileName>(),
				KnownPaths = [Path.Combine(Path.GetTempPath(), "a.jpg").As<AbsoluteFilePath>()],
				Model = "llava".As<OllamaModelName>(),
				DescribedAt = new DateTime(2026, 9, 27, 1, 7, 46, DateTimeKind.Utc),
				FileSizeBytes = 1,
				Description = "A dog on a beach.",
			};
			Console.SetIn(reader);
			Console.SetOut(output);

			int runs = input.Count(c => c == '\n');
			for (int i = 0; i < runs; i++)
			{
				run();
			}
		}
		finally
		{
			Console.SetIn(originalIn);
			Console.SetOut(originalOut);
			Program.Settings = originalSettings;
		}

		return output.ToString();
	}
}
