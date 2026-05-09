# BestelApp lokaal draaien

## Benodigdheden

- .NET 10 SDK
- PostgreSQL, via Docker Desktop of een lokale PostgreSQL installatie

De app maakt de tabellen en seed data automatisch aan bij het opstarten.

## Optie 1: met Docker Desktop

Start PostgreSQL:

```powershell
docker compose up -d
```

Start de webapp:

```powershell
$env:AdminSeed__Username='admin'
$env:AdminSeed__Password='kies-hier-een-sterk-wachtwoord'
dotnet run --launch-profile http
```

Open daarna:

```text
http://localhost:5088
```

## Optie 2: met lokale PostgreSQL

Maak een database en gebruiker aan:

```sql
CREATE USER bestelapp WITH PASSWORD 'bestelapp';
CREATE DATABASE bestelapp OWNER bestelapp;
```

Start daarna de webapp:

```powershell
$env:AdminSeed__Username='admin'
$env:AdminSeed__Password='kies-hier-een-sterk-wachtwoord'
dotnet run --launch-profile http
```

## Login

De admin gebruiker wordt bij de eerste start aangemaakt met de waarden uit `AdminSeed__Username` en `AdminSeed__Password`.

## Mobiel testen

Start de app op alle netwerkinterfaces:

```powershell
$env:AdminSeed__Username='admin'
$env:AdminSeed__Password='kies-hier-een-sterk-wachtwoord'
dotnet run --urls http://0.0.0.0:5088
```

Zoek het lokale IP-adres van je pc:

```powershell
ipconfig
```

Open op je gsm, op dezelfde wifi:

```text
http://<jouw-ip-adres>:5088
```

## Online hosten op Render

Deze repo bevat een `Dockerfile` en `render.yaml` voor Render.

Stappen:

1. Push de code naar GitHub.
2. Ga naar Render en kies **New > Blueprint**.
3. Selecteer je GitHub repo.
4. Render leest `render.yaml` en maakt automatisch:
   - een webservice `bestelapp`
   - een PostgreSQL database `bestelapp-db`
5. Deploy de blueprint.

De app gebruikt online automatisch de `DATABASE_URL` van Render.
Render zal ook vragen om `AdminSeed__Password` in te vullen. Kies daar een sterk wachtwoord; dit wordt niet opgeslagen in de repo.

Render verwacht dat de app luistert op `0.0.0.0` en de `PORT` environment variable. Dat is voorzien in de `Dockerfile`.
