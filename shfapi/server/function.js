import { onRequest } from "firebase-functions/v2/https";
import { app } from "./index.js";

export const api = onRequest({
  region: "asia-south1",
  maxInstances: 1,
  concurrency: 1,
  memory: "1GiB",
  timeoutSeconds: 120,
  secrets: ["ADMIN_BOOTSTRAP_KEY"],
}, app);
