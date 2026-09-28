import React from "react";
import ReactDOM from "react-dom/client";
import { BrowserRouter } from "react-router-dom";
import { App } from "./app/App";
import { loadRuntimeConfig, RuntimeConfigProvider } from "./app/runtimeConfig";
import "./styles.css";

const root = ReactDOM.createRoot(document.getElementById("root")!);

loadRuntimeConfig()
  .then((config) => root.render(
    <React.StrictMode>
      <RuntimeConfigProvider value={config}>
        <BrowserRouter><App /></BrowserRouter>
      </RuntimeConfigProvider>
    </React.StrictMode>,
  ))
  .catch((error: unknown) => root.render(
    <main className="auth-page"><section className="auth-card">
      <span className="eyebrow">CONFIGURATION ERROR</span>
      <h1>관리자 포털을 시작할 수 없습니다</h1>
      <p className="error-text">{error instanceof Error ? error.message : "runtime config 오류"}</p>
    </section></main>,
  ));
