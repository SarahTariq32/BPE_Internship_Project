# Run the classroom demo with Docker

Each clone runs its own Angular portal and SQL Server database. The Compose file binds the portal to the local machine and keeps the SQL port inside Docker. Each install generates its own passwords, TLS certificate and database. A GitHub repository distributes the source, while Docker runs the app on each person's computer.

## Start from a clean clone

Install Docker Desktop or Docker Engine with Docker Compose v2, set it to run Linux containers, and start Docker. Use an Intel or AMD x86-64 computer for the supported SQL Server container setup. Microsoft does not support the SQL Server Linux image under ARM emulation.

Open a terminal in the cloned project folder. Generate your local configuration once.

**Windows PowerShell**

```powershell
.\docker\initialize.ps1
docker compose up --build --wait
```

**macOS on Intel or Linux x86-64**

```sh
sh docker/initialize.sh
docker compose up --build --wait
```

The first build downloads the base images and restores the packages. Open [https://localhost:7448](https://localhost:7448). The web app creates a self-signed certificate for this local address. Your browser may ask you to accept it the first time. To inspect or import the certificate your own Docker container generated, export its public certificate with `docker compose cp portal:/certs/localhost.crt ./localhost.crt`. Keep the private key in its container volume. If port 7448 is occupied, choose a different `PORTAL_PORT` in your local `.env` and use that HTTPS port.

If a project-level script policy prevents running the initializer, copy `.env.example` to `.env` and fill both passwords privately. Use distinct strong passwords. For the SQL value, use letters, digits and an exclamation mark so it fits the demo connection string. Leave the original `.env.example` empty in Git. The initializers preserve an existing `.env`.

## Sign-ins and what to test

All seeded staff accounts use **DEMO_PASSWORD** from that clone's local `.env`. The SQL password is separate. Applicants use **Register as an applicant** on the sign-in page and choose their own password.

| Role | Email |
|---|---|
| HR | hr@internship.example |
| Hiring Manager | hiringmanager@internship.example |
| Panel lead | evaluationpanel@internship.example |
| Second reviewer | panelreviewer@internship.example |
| Approving Authority | approvingauthority@internship.example |

1. Start as a newly registered applicant. Submit a sample PDF for both seeded openings. Use Computer Science, semester 6, and fictional contact information.
2. **Operations Documentation Intern (CT2)** goes through HR checks and manager shortlisting directly to recommendation. Continue through authority approval, HR offer preparation, notification and closure. Check the applicant inbox for the offer.
3. **Business Process Analyst Intern (CT1)** goes through the same early checks and then scheduling. HR proposes the slot. The applicant and panel lead respond. HR confirms. Both panel accounts enter independent ratings. The lead enters joint feedback, then the manager recommends, the authority decides, and HR notifies and closes.
4. For clarification, submit an extra case with a missing CV. Have HR request a correction and set a short future deadline. Test the applicant inbox and correction on the same reference. Use another case to test expiry to HR policy review.
5. To test publication, make a fresh draft as Hiring Manager and verify it stays off the public page. Publish it as HR and check that it appears. The two examples are already published for convenience. The other exception checks are in the [role-based checklist](ROLE-TESTING.md). Use the Docker URL and the logins above when following that checklist.

The Docker copy applies migrations on startup. Stop and restart it with `docker compose down` and `docker compose up --wait`. Named volumes preserve the database, localhost certificate and Identity protection keys across ordinary restarts.

## Upload to GitHub

Upload or push the project source, including `Dockerfile`, `compose.yaml`, `docker/`, `.env.example` and `.github/`. Keep the actual `.env`, certificates, databases and generated build files out of Git. Your friend clones the repository and follows the startup steps above. The included GitHub Actions workflow exercises the existing SQL Server and browser acceptance tests against a fresh Compose stack after a push or pull request.

This distributes a reproducible local demo. A shared website with one common database still requires a hosted deployment.

- [Microsoft SQL Server on Docker support and persistence](https://learn.microsoft.com/en-us/sql/linux/install-upgrade/quickstart-install-docker)
- [Docker Compose environment configuration](https://docs.docker.com/compose/how-tos/environment-variables/variable-interpolation/)
