import { getApp, getApps, initializeApp } from "firebase/app";
import {
  getAuth,
  GoogleAuthProvider,
  type Auth,
} from "firebase/auth";

const projectId = String(import.meta.env.VITE_FIREBASE_PROJECT_ID || "siri-daa91").trim();
const apiKey = String(import.meta.env.VITE_FIREBASE_API_KEY || "").trim();
const appId = String(import.meta.env.VITE_FIREBASE_APP_ID || "").trim();

export const firebaseAuthConfigured = Boolean(apiKey && appId);
export const firebaseAuth: Auth | null = firebaseAuthConfigured
  ? getAuth(getApps().length ? getApp() : initializeApp({
    apiKey,
    authDomain: String(import.meta.env.VITE_FIREBASE_AUTH_DOMAIN || `${projectId}.firebaseapp.com`).trim(),
    projectId,
    appId,
  }))
  : null;
export const googleAuthProvider = new GoogleAuthProvider();
