// Desenvolvimento local no Windows. Mantenha o terminal aberto.
import { spawn, spawnSync } from "node:child_process";
import { join } from "node:path";
import { existsSync } from "node:fs";

const root = join(import.meta.dirname, "..");
const pg = join(process.env.TEMP, "brasil57-pgtest");
const data = join(pg, "data");
const local = process.env.LOCALAPPDATA;
const control = (...args) =>
  spawnSync(join(pg, "pgsql/bin/pg_ctl.exe"), ["-D", data, ...args], {
    stdio: "inherit",
  }).status;
if (!existsSync(join(data, "PG_VERSION"))) {
  throw Error("Banco ausente. Restaure o backup antes de iniciar.");
}
if (control("status") !== 0 &&
    control("-l", join(pg, "server.log"), "-o", "-p 15432 -h 127.0.0.1", "-w", "start") !== 0) {
  throw Error("Falha ao iniciar PostgreSQL.");
}
async function running(url) {
  try {
    return (await fetch(url, { signal: AbortSignal.timeout(8000) })).ok;
  } catch {
    return false;
  }
}
if (!(await running("http://127.0.0.1:8088/health/ready"))) {
  spawn(join(local, "brasil57-dotnet/dotnet.exe"), ["run", "--no-launch-profile"], {
    cwd: join(root, "backend/src/Brasil57.Api"),
    stdio: "inherit",
    env: {
      ...process.env,
      ASPNETCORE_ENVIRONMENT: "Development",
      Admin__LocalWithoutMfa: "true",
      ASPNETCORE_URLS: "http://127.0.0.1:8088",
      ConnectionStrings__Default: "Host=127.0.0.1;Port=15432;Database=brasil57_local;Username=brasil57_test",
      DataProtection__KeyPath: join(local, "Brasil57Local/keys"),
    },
  });
}
if (!(await running("http://localhost:3187/admin"))) {
  spawn(process.execPath, ["node_modules/next/dist/bin/next", "dev", "-H", "localhost", "-p", "3187"], {
    cwd: join(root, "apps/storefront"),
    stdio: "inherit",
  });
}
