// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.ImageDescriber.Verbs;

using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

using CommandLine;

using DustInTheWind.ConsoleTools.Controls;
using DustInTheWind.ConsoleTools.Controls.Menus;
using DustInTheWind.ConsoleTools.Controls.Menus.MenuItems;

[Verb("Menu", isDefault: true)]
internal sealed class Menu : BaseVerb<Menu>
{
	internal override void Run(Menu options)
	{
		Type[] verbs = [.. Program.Verbs.Where(verb => verb != GetType())];

		// ScrollMenu reads Console.CursorVisible, which .NET only supports on Windows
		if (OperatingSystem.IsWindows())
		{
			RunScrollMenu(verbs);
		}
		else
		{
			RunPromptMenu(Console.In, Console.Out, [.. verbs.Select(verb => (GetMenuText(verb), CreateVerbAction(verb)))]);
		}
	}

	internal static void RunPromptMenu(TextReader input, TextWriter output, IReadOnlyList<(string Text, Action Run)> items)
	{
		int exitChoice = items.Count + 1;

		while (true)
		{
			output.WriteLine();
			for (int i = 0; i < items.Count; i++)
			{
				output.WriteLine($"{i + 1}. {items[i].Text}");
			}

			output.WriteLine($"{exitChoice}. Exit");
			output.Write("Choose an option: ");

			string? line = input.ReadLine();
			if (line is null)
			{
				// End of input: nobody is left to choose, so stop rather than prompt forever
				output.WriteLine();
				return;
			}

			if (!int.TryParse(line.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int choice) || choice < 1 || choice > exitChoice)
			{
				output.WriteLine($"Enter a number from 1 to {exitChoice}.");
				continue;
			}

			if (choice == exitChoice)
			{
				return;
			}

			items[choice - 1].Run();
		}
	}

	private static void RunScrollMenu(Type[] verbs) => CreateScrollMenu(verbs).Repeater.Display();

	/// <summary>
	/// Builds the Windows menu: a <see cref="ScrollMenu"/> that a <see cref="ControlRepeater"/> shows
	/// again after each verb runs. The repeater loops until it is asked to close, so the Exit item
	/// closes the repeater itself; setting a flag outside it would never be seen.
	/// </summary>
	/// <param name="verbs">The verbs to list above Exit.</param>
	/// <param name="menuRepeater">The repeater to show the menu in; a new one when null. Tests pass their own.</param>
	internal static (ControlRepeater Repeater, LabelMenuItem ExitItem) CreateScrollMenu(Type[] verbs, ControlRepeater? menuRepeater = null)
	{
		ScrollMenu scrollMenu = new()
		{
			HorizontalAlignment = HorizontalAlignment.Left,
			ItemsHorizontalAlignment = HorizontalAlignment.Left,
			KeepHighlightingOnClose = true,
		};

		menuRepeater ??= new();
		menuRepeater.Control = scrollMenu;

		LabelMenuItem[] menuItems = [.. verbs.Select(CreateMenuItem)];

		LabelMenuItem exitItem = new()
		{
			Text = "Exit",
			Command = new ActionCommand(menuRepeater.RequestClose),
			IsEnabled = true,
		};

		scrollMenu.AddItems(menuItems);
		scrollMenu.AddItem(exitItem);

		return (menuRepeater, exitItem);
	}

	private sealed class ActionCommand(Action action) : ICommand
	{
		public bool IsActive => true;
		public void Execute() => action();
	}

	/// <summary>
	/// Returns an action that runs a fresh instance of the verb each time, so a path or query
	/// entered for one run is asked for again on the next rather than silently reused.
	/// </summary>
	internal static Action CreateVerbAction(Type verbType) => () => CreateVerb(verbType).Execute();

	private static BaseVerb CreateVerb(Type verbType)
	{
		BaseVerb? verb = Activator.CreateInstance(verbType) as BaseVerb;
		Debug.Assert(verb != null);
		return verb;
	}

	private static string GetMenuText(Type verbType)
	{
		string name = verbType.Name;
		string? helpText = verbType.GetCustomAttribute<VerbAttribute>()?.HelpText;
		return string.IsNullOrEmpty(helpText) ? name : $"{name} - {helpText}";
	}

	private static LabelMenuItem CreateMenuItem(Type verbType) => new()
	{
		Text = GetMenuText(verbType),
		Command = new ActionCommand(CreateVerbAction(verbType)),
		IsEnabled = true,
	};
}
