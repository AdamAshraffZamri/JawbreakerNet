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

| Role | Email | Password |
|---|---|---|
| Administrator | admin@nexscholar.test | Admin@123 |
| Organiser | organiser@nexscholar.test | Organiser@123 |
| Organiser 2 | organiser2@nexscholar.test | Organiser@123 |
| Trainer | trainer@nexscholar.test | Trainer@123 |
| Participant (holding the demo seat) | participant@nexscholar.test | Participant@123 |
| Participant (queue #1 to #5) | queue1@nexscholar.test to queue5@nexscholar.test | Participant@123 |

Test cards on the gateway checkout page:

| Card number | Result |
|---|---|
| 4242 4242 4242 4242 | Succeeds |
| 4000 0000 0000 0002 | Declined |
| 4000 0000 0000 9995 | Fails |

All data resets when the app restarts. The Administrator's **Demo console** can also reset it.
