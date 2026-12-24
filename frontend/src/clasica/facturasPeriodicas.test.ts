// V4a en la interfaz clásica: queda la lista, con lo que hay que hacer; la ficha es la de la interfaz React.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const periodica = (id: string, mas: object = {}) => ({
  id, nombre: `Cuota ${id}`, clienteNombre: "Frutas Levante SL", periodicidad: "Bimestral", proximaEmision: "2099-01-01", activa: true, estado: "Activa", total: 121, tocaEmitir: false, tocaRevisar: false, sinFacturar: 0, ultimoFallo: null, ...mas,
});

describe("Interfaz clásica: facturación periódica", () => {
  let ui: InterfazClasica;
  let dicho: string[];
  const pantalla = () => (ui.doc.body.textContent ?? "").replace(/\s+/g, " ");
  const marco = () => ui.doc.querySelector("iframe.ficha-react") as HTMLIFrameElement | null;

  beforeEach(() => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    dicho = [];
    ui.win.alert = (m?: unknown) => void dicho.push(String(m));
    ui.responder("/facturas-recurrentes", { cuerpo: [
      periodica("r1", { tocaRevisar: true, sinFacturar: 2 }), periodica("r2", { divisa: "USD", total: 50, activa: false, estado: "Pausada" }), periodica("r3", { estado: "Terminada", activa: false }),
    ] });
  });
  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("dice cómo va cada una y abre la ficha nueva", async () => {
    ui.win.ir("recurrentes");
    await ui.esperar();
    expect(pantalla()).toContain("Cuota r1Precios pendientes de revisión2 periodos sin facturar");
    expect(pantalla()).toContain("Bimestral");
    expect(pantalla()).toMatch(/50,00 (US\$|\$|USD)/);
    const botones = [...ui.doc.querySelectorAll("button")].map((b) => b.textContent);
    expect(botones.filter((b) => b === "Pausar" || b === "Reanudar")).toEqual(["Pausar", "Reanudar"]); // La terminada no lleva.
    ui.win.modalRecurrente("r1");
    expect(new URL(marco()!.src).pathname).toBe("/app/ficha/factura-periodica/r1");
    ui.win.modalRecurrente();
    expect(new URL(marco()!.src).pathname).toBe("/app/ficha/factura-periodica/nuevo");
  });

  it("al emitir dice las que han salido y las que no", async () => {
    ui.responder("/facturas-recurrentes/procesar", { cuerpo: { emitidas: 1, facturasCreadas: ["f1"], omitidas: ["«Cuota r1»: Pasa de su límite de riesgo."], avisos: [] } });
    await ui.win.procesarRecurrentes();
    await ui.esperar();
    expect(dicho).toEqual(["Se ha emitido 1 factura.\n«Cuota r1»: Pasa de su límite de riesgo."]);
  });
});
