# Regexer

**Find and replace, without the regex.** Regexer is a multi-line find-and-replace tool for Windows, as a standalone app and a Visual Studio extension. Type the text you're looking for, put `[[placeholders]]` where it changes, and rearrange it however you like.

**[Read the documentation](https://petejobi.github.io/Regexer/getting-started.html)** · [Cheat sheet](https://petejobi.github.io/Regexer/cheat-sheet.html) · [Download](https://github.com/PeteJobi/Regexer/releases)

<img width="1270" height="717" alt="Regexer turning while loops into for loops: the input on the left, the Find and Replace patterns in the middle, and the output on the right" src="https://github.com/user-attachments/assets/941fc830-ce1a-4f56-902f-8203d1cdc94f" />

## How it works

Regexer has four boxes:

- **Input:** the text to search through.
- **Find:** what to look for. It's plain text, with `[[placeholders]]` for the parts that change.
- **Replace:** what each match becomes, using the same placeholders.
- **Output:** the result.

Text outside the double brackets is matched as written, so characters like `.` and `(` need no escaping.

## Examples

### Swap names

Input

```
Doe, Jane
Smith, John
```

Find

```
[[last]], [[first|g]]
```

Replace

```
[[first]] [[last]]
```

Output

```
Jane Doe
John Smith
```

`g` (greedy) makes a placeholder take as much of the line as it can. Without it, a placeholder takes as little as possible.

### Turn an HTML list into Markdown

Input

```
<ul>
  <li>Eggs</li>
  <li>Bread</li>
  <li>Milk</li>
</ul>
```

Find

```
<ul>
  [[items|ml|<li>[[item]]</li>]]
</ul>
```

Replace

```
[[items|ml|- [[item]]]]
```

Output

```
- Eggs
- Bread
- Milk
```

`ml` (multi-line) matches a block of lines, each with the same pattern.

### Number, capitalise and sort

Input

```
fruit: pear, apple, fig
veg: leek, kale
```

Find

```
[[groups|ml|g|[[name|w]]: [[items|m|{, }|g|[[item|wg]]]]]]
```

Replace

```
[[groups|ml|[[##]]. [[name|c|fu]]: [[items|m| + |>]]]]
```

Output

```
1. Fruit: apple + fig + pear
2. Veg: kale + leek
```

`m` matches a list of items on a line, here inside each line of a block. `>` sorts the items.

### Refactor real code

Patterns can also handle code that's written a little differently each time. [See one pair of patterns](https://petejobi.github.io/Regexer/refactoring.html) turn jQuery Ajax calls from a real codebase into calls to a new function.

## What patterns can do

This is a summary. The [cheat sheet](https://petejobi.github.io/Regexer/cheat-sheet.html) lists every pattern.

### [Find](https://petejobi.github.io/Regexer/find.html)

| Pattern | Matches |
|---|---|
| `[[name]]` | Any text within a line, as little as possible |
| `[[name\|g]]`, `[[name\|o]]` | As much as possible, or text that may be missing |
| `[[name\|w]]`, `[[name\|d]]`, `[[name\|s]]` | Only word characters, digits or spaces |
| `[[name\|l]]` | Text that can include line breaks |
| `[[name\|<4>]]` | An exact number of characters |
| `[[name{regex}]]` | Your own regular expression |
| `[[name(this\|\|that)]]` | One of several alternatives |
| `[[name\|m\|{, }\|g\|pattern]]` | A list of items with a separator |
| `[[name\|ml\|g\|pattern]]` | A block of lines |
| `[[name\|ml\|x]]` | A block of lines, including empty ones that aren't indented |
| `[[name\|u\|text]]` | Optional items in any order |
| `[[~]]` | A line that isn't indented like the rest of the match. By itself, an empty line |

### [Replace](https://petejobi.github.io/Regexer/replace.html)

| Pattern | Writes |
|---|---|
| `[[name]]` | The captured text |
| `[[name\|c\|u]]` | The text in another case |
| `[[name\|d\|3\|, ]]` | The text several times, with a separator |
| `[[name\|e\|m+5]]` | The result of a sum |
| `[[#]]`, `[[##]]` | The number of the match, or of the item in a list |
| `[[name\|o\|text]]` | Some text, only if `name` was found |
| `[[name\|m\|, \|>]]` | A list, sorted or reversed if you like |
| `[[name\|ml\|- [[item]]]]` | A block, with each line rewritten |
| `[[~]]` | A line at the left edge, without the match's indentation |

## Download

Get the latest version from the [releases page](https://github.com/PeteJobi/Regexer/releases). Regexer is made for Windows 10 and 11, and hasn't been tested on other versions.

- The **self-contained** release runs as it is.
- The regular release is smaller, but needs the [.NET Desktop Runtime](https://dotnet.microsoft.com/en-us/download).
- `RegexerVsix.vsix` is the [Visual Studio extension](#visual-studio-extension).

## Using the app

This is a summary. See [Standalone app](https://petejobi.github.io/Regexer/app.html) in the documentation for the rest.

- **Suggestions** appear as you type inside `[[`. Press <kbd>Ctrl</kbd> + <kbd>Space</kbd> to bring them up yourself. If nothing shows, the pattern so far isn't valid or you're not inside one.
- **Templates** save a Find and Replace pair for later. They're text files in a `RegexerTemplates` folder, normally next to the app.
- **Open input** and **Save output** read from and write to a file.
- **Copy output to input** lets you run more patterns on the result.

## Visual Studio extension

The extension adds a Regexer window to Visual Studio 2022 (17.14) and later. It finds and replaces in the open document, a selection, a project, the solution or any folder. To install it, download `RegexerVsix.vsix` from the [releases page](https://github.com/PeteJobi/Regexer/releases), close Visual Studio and open the file. See [Visual Studio extension](https://petejobi.github.io/Regexer/visual-studio.html) in the documentation.

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). In the `RegexerUIV2` folder, run:

```
dotnet publish -c Release -r win-x64 -p:PublishSingleFile=true --self-contained false
```

Then run `RegexerUIV2.exe` from `bin\Release\net10.0-windows\win-x64\publish`.

For the Visual Studio extension, run this in the repository's root folder:

```
dotnet build RegexerVsix -c Release
```

Then close Visual Studio and open `RegexerVsix.vsix` from `RegexerVsix\bin\Release\net48`.

The documentation's pages and examples are in [`docs`](docs). To build the site into `docs/site`, run this in the repository's root folder:

```
dotnet run --project RegexerDocs
```

## License

[MIT](LICENSE.md)
