export function createResilientStorage({ database, backup, retryIntervalMs = 15000 }) {
  let databaseReady = false;
  let backupReady = false;
  let latest = null;
  let retryTimer;
  let syncInProgress = false;

  async function initialize() {
    const results = await Promise.allSettled([
      database.initialize().then(() => { databaseReady = true; }),
      backup.initialize().then(() => { backupReady = true; }),
    ]);
    retryTimer = setInterval(() => { void retrySync(); }, retryIntervalMs);
    retryTimer.unref?.();
  }

  async function loadSnapshot() {
    const results = await Promise.allSettled([
      databaseReady ? database.loadSnapshot() : Promise.reject(new Error("Azure SQL is unavailable")),
      backupReady ? backup.load() : Promise.reject(new Error("Azure Blob backup is unavailable")),
    ]);
    const sqlSnapshot = results[0].status === "fulfilled" ? results[0].value : null;
    const blobSnapshot = results[1].status === "fulfilled" ? results[1].value : null;
    if (results.every((result) => result.status === "rejected")) {
      throw new AggregateError(results.map((result) => result.reason), "Could not load data from Azure SQL or Blob backup.");
    }
    if (results[0].status === "rejected" && !blobSnapshot) {
      throw new Error("Azure SQL is unavailable and no Blob backup snapshot exists.");
    }
    if (results[1].status === "rejected" && !sqlSnapshot) {
      throw new Error("Azure Blob backup is unavailable and Azure SQL has no snapshot.");
    }
    if (!sqlSnapshot && !blobSnapshot) return null;
    latest = !sqlSnapshot || (blobSnapshot && blobSnapshot.updatedAt > sqlSnapshot.updatedAt)
      ? blobSnapshot
      : sqlSnapshot;
    void retrySync();
    return latest;
  }

  async function load() {
    return (await loadSnapshot())?.data ?? null;
  }

  async function save(data) {
    const snapshot = { data, updatedAt: new Date().toISOString() };
    latest = snapshot;
    const writes = [
      databaseReady ? database.save(data, snapshot.updatedAt) : Promise.reject(new Error("Azure SQL is unavailable")),
      backupReady ? backup.save(data, snapshot.updatedAt) : Promise.reject(new Error("Azure Blob backup is unavailable")),
    ].map((write, index) => write.then(
      () => { if (index === 0) databaseReady = true; else backupReady = true; },
      (error) => {
        if (index === 0) databaseReady = false;
        else backupReady = false;
        throw error;
      },
    ));
    // Return when either Azure store has committed, or after a short bound so
    // the API can write its local journal and keep serving during outages.
    await Promise.race([
      Promise.any(writes).catch(() => {}),
      new Promise((resolve) => setTimeout(resolve, 2000)),
    ]);
    return snapshot;
  }

  async function retrySync() {
    if (!latest || syncInProgress) return;
    syncInProgress = true;
    try {
      const results = await Promise.allSettled([
        (async () => {
          if (!databaseReady) await database.initialize();
          await database.save(latest.data, latest.updatedAt);
          databaseReady = true;
        })(),
        (async () => {
          if (!backupReady) await backup.initialize();
          await backup.save(latest.data, latest.updatedAt);
          backupReady = true;
        })(),
      ]);
      if (results[0].status === "rejected") databaseReady = false;
      if (results[1].status === "rejected") backupReady = false;
    } finally {
      syncInProgress = false;
    }
  }

  async function health() {
    const checks = await Promise.allSettled([database.ping(), backup.ping()]);
    databaseReady = checks[0].status === "fulfilled";
    backupReady = checks[1].status === "fulfilled";
    return { database: databaseReady ? "connected" : "unavailable", backup: backupReady ? "connected" : "unavailable" };
  }

  return { initialize, load, loadSnapshot, save, health };
}
