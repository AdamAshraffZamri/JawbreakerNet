# JawbreakerNet
This repository used for Application Development course group project assesment

## NexScholar prototype

A clickable prototype of the NexScholar workshop system (modules M1 to M6, all four roles). It runs on in-memory demo data, with no database to set up. See [docs/PROTOTYPE_PLAN.md](docs/PROTOTYPE_PLAN.md) for what it covers.

### Run it

Requires the .NET 10 SDK.

- **Visual Studio:** open `NexScholar.slnx` and press F5.
- **Command line:**

  ```
  dotnet run --project src/NexScholar.Web
  ```

  Then open http://localhost:5229.

The login page lists the test accounts, each with a one-click **Use** button:


