import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import { BrowserRouter } from "react-router-dom";
import { App } from "./App";
import { ProveedorAuth } from "./lib/auth";
import { ProveedorToast } from "./lib/toast";
// Letra Lato servida por la propia aplicación (sin internet); la clásica usa los mismos ficheros (sync-tokens).
import "@fontsource/lato/400.css";
import "@fontsource/lato/400-italic.css";
import "@fontsource/lato/700.css";
import "@fontsource/lato/700-italic.css";
import "./styles/tokens.css";
import "./styles/base.css";

// Restaura el tema elegido por la persona. Se comparte clave y atributo con la interfaz
// clásica (localStorage "tema" + <html data-theme="dark">), así la preferencia viaja entre
// ambas mitades al estar en el mismo origen.
try {
  if (localStorage.getItem("tema") === "dark") {
    document.documentElement.setAttribute("data-theme", "dark");
  }
} catch {
  /* almacenamiento no disponible */
}

createRoot(document.getElementById("root")!).render(
  <StrictMode>
    <BrowserRouter basename="/app">
      <ProveedorToast>
        <ProveedorAuth>
          <App />
        </ProveedorAuth>
      </ProveedorToast>
    </BrowserRouter>
  </StrictMode>,
);
