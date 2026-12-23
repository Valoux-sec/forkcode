# Contributing

You need Windows and the .NET 11 SDK. `dotnet run --project src` starts the program, `dotnet test tests` runs the tests.

- `src/Services/AgentService.cs`: the conversation with the model and its tools
- `src/Services/Approvals.cs`: what is asked before a tool runs. A new tool is asked by default; keep it so.
- `src/Editor/`: the code editor (plain HTML and JavaScript)
- `src/Languages/`: translations

**Add a language:** copy `src/Languages/en.txt` to for example `de.txt`, translate the right-hand sides, and add the find bar's texts in `src/Editor/texts.js`. The tests check that nothing is missing.

The source texts and many comments are Turkish; English is just as welcome in new code. Please add a test for a fix where one is possible.

Found a way for the model to act without being asked? Please report it privately under **Security > Report a vulnerability**.
