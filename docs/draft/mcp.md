# Drawing with an AI

ARTO Draft is an MCP server. Claude, ChatGPT, Gemini or another MCP client drafts, details and presents on the drawing open in the
window. You see every change and undo it with `U`. Choose the project in ARTO Launcher and open Draft before making tool calls.

There are two ways to use it.

## In the command bar

Type `AGENT`, choose the AI and turn it on. Then start a line with `/`.

| AI | Needs | Tried |
| --- | --- | --- |
| Claude | Claude Code, or the Claude desktop app | The start-up only, for this version |
| Codex (ChatGPT) | Codex CLI on PATH, signed in with `codex login` | Live ChatGPT login on Windows, using the Draft agent's CLI arguments and an isolated test pipe |
| Gemini | `npm install -g @google/gemini-cli`, then `gemini` once to sign in | With a stand-in for the online model, on Linux |

Each is started with the drawing's tools and without its own tools for files, programs and the web. Your own Codex settings, such as the
model, are not used. To use another program, or other options, edit `agent.json` in `%LOCALAPPDATA%\Arto Draft`: the request goes to the
program's standard input, `{mcpConfig}` stands for a file with the MCP settings and `{program}` for `Esti.WinUI.exe`.

The Windows test used `codex exec` with the built-in Codex arguments and a blank drawing. The client read the drawing
and drafting guide, created two floors and fitted a stair, then read the stairs schedule and requested the section image.
The MCP bridge returned one stair with 20 risers of 175 mm. A separate protocol check verified failed batch rollback,
undo to an empty drawing and redo to 92 objects. The test used a separate pipe name and settings folder.

The command-bar test selected Codex (ChatGPT) in `AGENT` and submitted a `/` request for a study with a door and windows.
The openings schedule distinguishes `WINDOW W1` (the declared sliding type) from `WINDOW W 1200` (a fixed window by width).
For a width-only window, the default height is the lintel elevation less the sill elevation. An explicit height takes precedence.

## From another AI app

`AGENT` also gives the setup text for each app, with the path on your PC filled in, and says where it goes: the Claude desktop app, Claude
Code, the ChatGPT desktop app and Codex, Gemini CLI, Cursor, GitHub Copilot in VS Code, Kiro, Windsurf and LM Studio. Restart the app after adding
it. Any other app that starts local (stdio) MCP servers can use `Esti.WinUI.exe --mcp`. ChatGPT on the web cannot: it reaches only
servers on the internet. The app must be on the same PC as ARTO Draft.

## Ask for

- "Draft a 2 bedroom flat 9 m by 12 m, entrance on the south."
- "Detail this plan: dimensions, door and window schedule, specifications."
- "Make a presentation plan with room colours and export it as an A3 PDF at 1:100."

The server also offers the prompts `drafting`, `detailing` and `presentation`.

## Tools

| Tool | What it does |
| --- | --- |
| `get_drawing`, `get_standards`, `list_entities`, `get_schedules` | Read the drawing, project sizes and schedules |
| `get_guide` | How to draft, detail, present, and which tab and layer each thing belongs to |
| `run_commands` | Draw with command lines, as one undo step; `tab`, `layer` and `level` say where |
| `check_drawing` | Open wall ends, rooms without names or doors, missing dimensions, things on the wall layer |
| `view_drawing` | A picture of all or part, of one level or tab, in screen, colour or mono, with room colours |
| `export_drawing` | PNG or PDF into a `Presentation` folder beside the saved drawing |
| `get_attachment` | The text files and images attached in the command bar |
| `undo`, `redo` | |

It cannot open or save drawings. The only files it writes are exports, and it never overwrites one.
It sees only the files you attach, never others on the PC.
The AI's online service receives what it reads from your drawing and attachments.
