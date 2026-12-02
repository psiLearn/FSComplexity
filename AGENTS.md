# Project guidance

## Working style
- Keep changes small, focused, and easy to review.
- Before adding dependencies or architecture, explain the concrete need in the change.
- Prefer clear F# code that uses the type system to make invalid states harder to represent.
- Preserve existing user changes; inspect `git diff` before editing tracked files.

## F# conventions
- Use immutable data by default; introduce mutation only where it simplifies a measured or clear boundary.
- Model alternatives with discriminated unions and optional values with `option`; avoid sentinel values and nulls.
- Keep functions small and pipeline-friendly. Use pattern matching for branching over domain cases.
- Make error handling explicit with `Result` for expected failures; reserve exceptions for exceptional conditions and translate them at boundaries.
- Keep module and file names aligned. In project files, list `.fs` files in dependency order.
- Favor types and functions close to their domain; avoid premature abstractions and broad utility modules.
- Add XML documentation to public library APIs. Keep app internals straightforward.
- Format consistently with Fantomas when available; do not reformat unrelated files.

## Validation
- For code changes, build the affected project and run relevant existing tests when asked or when needed to verify the change.
- Do not claim a check passed unless it was run in the current checkout.

## Session memory
- Read `memory/MEMORY.md` when resuming non-trivial work in this repository.
- After a substantial task, update that file with durable project decisions and discoveries. Do not copy secrets or machine-specific paths.
- Keep temporary task notes out of permanent memory.
