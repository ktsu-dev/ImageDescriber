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
			RunScrollMenu(verbs, options);
		}
		else
		{
			RunPromptMenu(Console.In, Console.Out, [.. verbs.Select(verb => (GetMenuText(verb), CreateVerbAction(verb, options)))]);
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

	private static void RunScrollMenu(Type[] verbs, BaseVerb options) => CreateScrollMenu(verbs, options: options).Repeater.Display();

	/// <summary>
	/// Builds the Windows menu: a <see cref="ScrollMenu"/> that a <see cref="ControlRepeater"/> shows
	/// again after each verb runs. The repeater loops until it is asked to close, so the Exit item
	/// closes the repeater itself; setting a flag outside it would never be seen.
	/// </summary>
	/// <param name="verbs">The verbs to list above Exit.</param>
	/// <param name="menuRepeater">The repeater to show the menu in; a new one when null. Tests pass their own.</param>
	/// <param name="options">The options the menu was started with, given to every verb it runs.</param>
	internal static (ControlRepeater Repeater, LabelMenuItem ExitItem) CreateScrollMenu(Type[] verbs, ControlRepeater? menuRepeater = null, BaseVerb? options = null)
	{
		ScrollMenu scrollMenu = new()
		{
			HorizontalAlignment = HorizontalAlignment.Left,
			ItemsHorizontalAlignment = HorizontalAlignment.Left,
			KeepHighlightingOnClose = true,
		};

		menuRepeater ??= new();
		menuRepeater.Control = scrollMenu;

		LabelMenuItem[] menuItems = CreateMenuItems(verbs, options);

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
	/// <param name="verbType">The verb to run.</param>
	/// <param name="options">
	/// The options the menu was started with. Their -p, -e and -m are given to every verb it runs.
	/// </param>
	internal static Action CreateVerbAction(Type verbType, BaseVerb? options = null) => () => CreateVerb(verbType, options).Execute();

	/// <summary>
	/// Creates the verb a menu entry runs. The -p, -e and -m given with no verb are parsed onto the menu,
	/// so they are copied onto the verb; otherwise Scan asked for the path again and every verb used the
	/// saved endpoint and model, not the ones just given (ktsu-dev/ImageDescriber#229).
	/// </summary>
	internal static BaseVerb CreateVerb(Type verbType, BaseVerb? options = null)
	{
		BaseVerb? verb = Activator.CreateInstance(verbType) as BaseVerb;
		Debug.Assert(verb != null);
		if (options is not null)
		{
			verb.PathString = options.PathString;
			verb.EndpointString = options.EndpointString;
			verb.ModelString = options.ModelString;
		}

		return verb;
	}

	private static string GetMenuText(Type verbType)
	{
		string name = verbType.Name;
		string? helpText = verbType.GetCustomAttribute<VerbAttribute>()?.HelpText;
		return string.IsNullOrEmpty(helpText) ? name : $"{name} - {helpText}";
	}

	/// <summary>
	/// The Windows scroll menu's entries, one per verb, each running a fresh verb given the menu's options.
	/// </summary>
	internal static LabelMenuItem[] CreateMenuItems(IEnumerable<Type> verbs, BaseVerb? options) =>
		[.. verbs.Select(verb => CreateMenuItem(verb, options))];

	private static LabelMenuItem CreateMenuItem(Type verbType, BaseVerb? options) => new()
	{
		Text = GetMenuText(verbType),
		Command = new ActionCommand(CreateVerbAction(verbType, options)),
		IsEnabled = true,
	};
}
