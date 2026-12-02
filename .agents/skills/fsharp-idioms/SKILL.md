---
name: fsharp-idioms
description: Apply practical F# design and implementation conventions in this repository.
---

# F# idioms

Use this guide when creating or reviewing F# code here.

1. Start from domain types. Use records for product types and discriminated unions for alternatives; make invalid combinations unrepresentable where that stays simple.
2. Prefer immutable values, pure functions, and explicit inputs/outputs. Isolate I/O at application boundaries.
3. Use `option` for absence and `Result<'value, 'error>` for expected failures. Match all cases explicitly; do not encode failure with magic values or catch-and-ignore exceptions.
4. Choose the simplest flow construct that reads clearly. Use pipelines for linear transformations, `let` bindings for meaningful intermediate values, and computation expressions when they improve control flow.
5. Keep modules cohesive and files in dependency order. Avoid generic helper layers until there is repeated, concrete need.
6. Give public library APIs useful XML documentation and meaningful names. Avoid comments that merely restate code.
7. Keep asynchronous work asynchronous end to end; do not block on tasks. Propagate cancellation where the surrounding API supports it.
8. Format with the repository's formatter configuration. Review the diff for unrelated churn.

When reviewing, report only actionable issues with a location, impact, and a concrete improvement. Do not impose a pattern when the existing code is already clear and type-safe.
