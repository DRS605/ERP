// El puesto de venta es una pantalla React: la interfaz clásica lo abre encima, sin menú.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

describe("Interfaz clásica: el puesto de venta", () => {
  let ui: InterfazClasica;
  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
  });
  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });
  const marco = () => ui.doc.querySelector<HTMLIFrameElement>("iframe.ficha-react");

  it("se abre al entrar en él, y al salir se puede volver a abrir", async () => {
    await ui.win.ir("tpv");
    await ui.esperar();
    expect(marco()!.getAttribute("src")).toBe("/app/ficha/tpv/nuevo");
    expect(marco()!.title).toBe("Puesto de venta");
    ui.win.cerrarFichaReact();
    expect(marco()).toBeNull();
    [...ui.doc.querySelectorAll("button")].find((b) => b.textContent === "Abrir")!.click();
    expect(marco()).not.toBeNull();
  });
});
