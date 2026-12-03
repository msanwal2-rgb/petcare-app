import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { RouterProvider } from "react-router";
import "./fonts";
import "./index.css";
import { router } from "./routes";
import { installErrorReporting } from "./lib/errorReporting";

// Errors nothing else caught go to the error log (STATUS §3-MON, Phase 2).
installErrorReporting();

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <RouterProvider router={router} />
  </StrictMode>,
);
