import React from "react";
import ReactDOM from "react-dom/client";
import App from "./App";
import "./styles.css";

const clarityProjectId = import.meta.env.VITE_CLARITY_PROJECT_ID?.trim();
if (clarityProjectId) {
  const clarityWindow = window as Window & {
    clarity?: (...args: unknown[]) => void;
  };
  if (!clarityWindow.clarity) {
    const clarity = Object.assign(
      (...args: unknown[]) => {
        clarity.q.push(args);
      },
      { q: [] as unknown[][] },
    );
    clarityWindow.clarity = clarity;
  }

  const clarityScript = document.createElement("script");
  clarityScript.async = true;
  clarityScript.src = `https://www.clarity.ms/tag/${encodeURIComponent(clarityProjectId)}`;
  document.head.appendChild(clarityScript);
}

ReactDOM.createRoot(document.getElementById("root")!).render(
  <React.StrictMode>
    <App />
  </React.StrictMode>,
);
