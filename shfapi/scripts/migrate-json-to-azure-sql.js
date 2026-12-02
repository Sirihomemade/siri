import { mkdir, readFile, writeFile } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { createAzureSqlPool, createAzureSqlStorage } from "../server/azure-sql-storage.js";

const scriptDirectory = path.dirname(fileURLToPath(import.meta.url));
const sourcePath = path.resolve(process.env.DATA_FILE || path.join(scriptDirectory, "../server/data.json"));
const rawArguments = process.argv.slice(2);
const argumentsSet = new Set(rawArguments);
const allowedArguments = new Set(["--apply", "--replace"]);
for (const argument of argumentsSet) {
  if (!allowedArguments.has(argument)) throw new Error(`Unknown argument: ${argument}`);
}
if (argumentsSet.has("--replace") && !argumentsSet.has("--apply")) {
  throw new Error("Use --replace together with --apply to replace existing Azure SQL state.");
}

const source = JSON.parse(await readFile(sourcePath, "utf8"));
for (const name of ["products", "orders", "customers"]) {
  if (!Array.isArray(source[name])) throw new Error(`Source JSON must contain a ${name} array.`);
}
source.payments ||= [];
source.adminUsers ||= [];
source.supportTickets ||= [];
source.productSearches ||= [];

const counts = Object.fromEntries(
  ["products", "orders", "customers", "adminUsers", "payments", "supportTickets", "productSearches"]
    .map((name) => [name, source[name].length]),
);
console.log(`Source file: ${sourcePath}`);
console.log(`Records: ${JSON.stringify(counts)}`);

if (!argumentsSet.has("--apply")) {
  console.log("Dry run only. Review the record counts, then use --apply to write to Azure SQL.");
  process.exit(0);
}

if (String(process.env.DB_DRIVER || "azure-sql").trim().toLowerCase() !== "azure-sql") {
  throw new Error("Set DB_DRIVER=azure-sql in the environment used for this migration.");
}

const pool = createAzureSqlPool();
const storage = createAzureSqlStorage(pool);
try {
  await storage.initialize();
  const existing = await storage.load();
  if (existing && !argumentsSet.has("--replace")) {
    throw new Error("Azure SQL already contains app data. Stop the App Service, back up the database, and use --apply --replace only if you intend to replace that data.");
  }

  if (existing) {
    const backupDirectory = path.resolve(scriptDirectory, "../backups");
    await mkdir(backupDirectory, { recursive: true });
    const timestamp = new Date().toISOString().replace(/[:.]/g, "-");
    const backupPath = path.join(backupDirectory, `azure-sql-before-import-${timestamp}.json`);
    await writeFile(backupPath, `${JSON.stringify(existing, null, 2)}\n`, { flag: "wx" });
    console.log(`Existing Azure SQL state backed up to ${backupPath}`);
  }

  await storage.save(source);
  const imported = await storage.load();
  for (const name of Object.keys(counts)) {
    if (imported[name]?.length !== counts[name]) {
      throw new Error(`Import verification failed for ${name}: expected ${counts[name]}, got ${imported[name]?.length ?? 0}.`);
    }
  }
  console.log("Azure SQL import verified.");
} finally {
  await pool.close();
}
