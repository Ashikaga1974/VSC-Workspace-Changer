# Contributing

Thanks for your interest in improving VSCodeWorkspaceSwitcher!

## Getting started

1. Install the **.NET 10 SDK** (Windows, WPF).
2. Build and run:
   ```powershell
   dotnet build VSCodeWorkspaceSwitcher.slnx -c Debug
   dotnet run --project src/VSCodeWorkspaceSwitcher.App
   ```
3. Run the tests:
   ```powershell
   dotnet test VSCodeWorkspaceSwitcher.slnx
   ```

## Pull requests

- Keep changes small and focused.
- Add or update tests for new behavior.
- Keep the `README.md` up to date when features change.
- Make sure `dotnet build` and `dotnet test` pass before opening a PR.

## Coding style

- Code (identifiers, types) in **English**; comments may be in German,
  matching the existing codebase.
- Prefer small, focused methods.
- Only comment the *why* where it is not obvious.

## Reporting bugs and requesting features

Please use the issue templates under **Issues → New issue**.
