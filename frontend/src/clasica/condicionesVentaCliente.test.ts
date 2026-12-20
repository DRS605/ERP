// T3a en la interfaz clásica: al elegir el cliente, la factura propone sus condiciones de venta
// (Incoterm, portes, pronto pago y observaciones para documentos) y envía lo que queda en el formulario,
// también el «sin Incoterm» o «sin observaciones» elegidos a propósito.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const CLIENTES = [
  {
    id: "c1", nombre: "Exportadora Levante SL", recargoEquivalencia: false, porcentajeIrpfDefecto: 0,
    incoterm: "FCA", portes: "Debidos", descuentoProntoPago: 2, observacionesDocumentos: "Descargar en muelle 3.",
  },
  { id: "c2", nombre: "Bar La Plaza", recargoEquivalencia: false, porcentajeIrpfDefecto: 0, portes: "NoAplica", descuentoProntoPago: 0, esPotencial: true },
];

describe("Interfaz clásica: condiciones de venta del cliente en la factura", () => {
  let ui: InterfazClasica;
  const valor = (id: string) => (ui.doc.getElementById(id) as HTMLInputElement).value;
  const poner = (id: string, v: string) => { (ui.doc.getElementById(id) as HTMLInputElement).value = v; };
  const elegirCliente = (id: string) => {
    poner("f_cli", id);
    ui.win.facClientePick();
  };
  const enviada = async () => {
    (ui.doc.getElementById("modalOk") as HTMLButtonElement).click();
    await ui.esperar();
    return ui.peticiones.find((p) => p.metodo === "POST" && p.url === "/facturas")?.cuerpo as Record<string, unknown>;
  };

  beforeEach(async () => {
    ui = cargarInterfazClasica();
    ui.iniciarSesion();
    ui.responder("/clientes", { cuerpo: CLIENTES });
    ui.responder("/productos", { cuerpo: [{ id: "p1", nombre: "Servicio", precioUnitario: 100, codigoIva: "IVA21", tipo: "Servicio" }] });
    ui.responder("/facturas", (p) => (p.metodo === "POST" ? { estado: 201, cuerpo: { id: "f1", estado: "Emitida" } } : { cuerpo: [] }));
    await ui.win.modalFactura();
    await ui.esperar();
    await ui.win.facLineaProd(0, "p1");
    await ui.esperar();
  });

  afterEach(() => {
    expect(ui.errores).toEqual([]);
    ui.cerrar();
  });

  it("propone las condiciones de la ficha y las envía", async () => {
    elegirCliente("c1");
    expect(valor("f_inco")).toBe("FCA");
    expect(valor("f_portes")).toBe("Debidos");
    expect(valor("f_pp")).toBe("2");
    expect(valor("f_obs")).toBe("Descargar en muelle 3.");

    expect(await enviada()).toMatchObject({ clienteId: "c1", incoterm: "FCA", portes: "Debidos", descuentoProntoPago: 2, observaciones: "Descargar en muelle 3." });
  });

  it("lo que se quita a propósito viaja vacío para que el servidor no vuelva a ponerlo", async () => {
    elegirCliente("c1");
    poner("f_inco", "");
    poner("f_obs", "");
    poner("f_pp", "0");

    expect(await enviada()).toMatchObject({ incoterm: "", observaciones: "", descuentoProntoPago: 0, portes: "Debidos" });
  });

  it("al cambiar de cliente sustituye las observaciones propuestas pero no las escritas a mano", () => {
    elegirCliente("c1");
    elegirCliente("c2");
    expect(valor("f_obs")).toBe("");
    expect(valor("f_inco")).toBe("");
    expect(valor("f_portes")).toBe("NoAplica");

    poner("f_obs", "Nota propia");
    elegirCliente("c1");
    expect(valor("f_obs")).toBe("Nota propia");
  });

  it("avisa de que un cliente potencial no se puede facturar", () => {
    elegirCliente("c2");
    expect(ui.doc.getElementById("f_cli_resumen")!.textContent).toContain("potencial");
  });
});
