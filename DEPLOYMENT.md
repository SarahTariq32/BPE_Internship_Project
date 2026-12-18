# Run the Internship Portal release

The release ZIP contains the Angular build, ASP.NET Core server and EF Core migrations. It contains no accounts, application records, documents or passwords. Each installation starts with its own SQL Server database.

## Local Windows demonstration

Install the .NET 11 SDK and SQL Server LocalDB. Extract the ZIP and open PowerShell in the folder containing server.dll. Run:

```powershell
sqllocaldb start MSSQLLocalDB
dotnet dev-certs https --trust
dotnet server.dll --migrate
dotnet server.dll --provision
```

Run the provisioning command once per staff role and choose a private password for each account. The roles are HiringManager, HR, EvaluationPanel and ApprovingAuthority. The terminal prompts for email and password. Register the applicant from the portal.

```powershell
dotnet server.dll --urls https://localhost:7443
```

Open [the portal](https://localhost:7443). The Hiring Manager creates a draft and assigns the approving authority, plus a panel representative for an assessment opening. HR publishes the draft. Create one opening with an assessment and one without an assessment to test both routes.

## Hosted classroom demonstration

Deploy the extracted files to an HTTPS-capable ASP.NET Core 11 host. Use a separate SQL Server database for the demonstration. Configure ConnectionStrings__Portal in the host's private settings, apply the migrations to that database, then provision new staff accounts and publish fictional openings. The Angular files are served from the same origin as the API. The LocalDB instance and accounts from your desktop stay on your desktop.

The release has been verified locally with HTTPS and SQL Server LocalDB. A public URL requires an available ASP.NET Core host and SQL Server connection.
