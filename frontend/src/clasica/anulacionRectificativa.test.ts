// B0-8 en la interfaz clásica: las líneas de factura, pedido y presupuesto viajan con su artículo; la
// rectificativa parte de TODAS las líneas de la original (con su artículo); y la ficha de la factura
// lista los cobros con «Deshacer» y ofrece anular.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const CLIENTES = [{ id: "c1", nombre: "Cliente SL" }];
const PRODUCTOS = [{ id: "p1", nombre: "Saco de pienso", precioUnitario: 20, codigoIva: "IVA21", tipo: "Bien" }];
const FACTURA = {
  id: "f1", numeroCompleto: "FA2026-7", clienteId: "c1", clienteNombre: "Cliente SL", clienteNif: "B12345674",
  fechaEmision: "2026-12-01", fechaVencimiento: "2026-12-31", estado: "Emitida", tipo: "Ordinaria",
  baseImponible: 300, cuotaIva: 63, recargoTotal: 0, retencionIrpf: 0, porcentajeIrpf: 0, total: 363,
  lineas: [
    { productoId: "p1", descripcion: "Saco de pienso", cantidad: 10, precioUnitario: 20, porcentajeDescuento: 0, codigoIva: "IVA21", porcentajeIva: 21, base: 200 },
    { productoId: null, descripcion: "Portes", cantidad: 1, precioUnitario: 100, porcentajeDescuento: 0, codigoIva: "IVA10", porcentajeIva: 10, base: 100 },
  ],
};

let ui: InterfazClasica;
const cuerpo = (metodo: string, url: string) =>
  ui.peticiones.find((p) => p.metodo === metodo && p.url === url)?.cuerpo as Record<string, unknown> | undefined;
const aceptar = async () => {
  (ui.doc.getElementById("modalOk") as HTMLButtonElement).click();
  await ui.esperar();
};

beforeEach(() => {
  ui = cargarInterfazClasica();
  ui.iniciarSesion();
  ui.responder("/clientes", { cuerpo: CLIENTES });
  ui.responder("/productos", { cuerpo: PRODUCTOS });
});

afterEach(() => {
  expect(ui.errores).toEqual([]);
  ui.cerrar();
});

describe("Interfaz clásica: las líneas llevan su artículo", () => {
  const elegirCliente = () => {
    (ui.doc.getElementById("f_cli") as HTMLInputElement).value = "c1";
    ui.win.facClientePick();
  };

  it("la factura envía el artículo de cada línea", async () => {
    ui.responder("/facturas", (p) => (p.metodo === "POST" ? { estado: 201, cuerpo: { id: "f9", estado: "Emitida" } } : { cuerpo: [] }));
    await ui.win.modalFactura();
    await ui.esperar();
    elegirCliente();
    await ui.win.facLineaProd(0, "p1");
    await ui.esperar();

    await aceptar();

    const lineas = cuerpo("POST", "/facturas")?.lineas as Array<Record<string, unknown>>;
    // Sin tocar el precio, lo pone el servidor: el del cliente ese día.
    expect(lineas[0]).toMatchObject({ productoId: "p1", descripcion: "Saco de pienso", precioUnitario: null });
  });

  it("duplicar una factura conserva el artículo de sus líneas", async () => {
    ui.responder("/facturas", (p) => (p.metodo === "POST" ? { estado: 201, cuerpo: { id: "f9", estado: "Emitida" } } : { cuerpo: [] }));
    await ui.win.modalFactura(FACTURA);
    await ui.esperar();

    await aceptar();

    const lineas = cuerpo("POST", "/facturas")?.lineas as Array<Record<string, unknown>>;
    expect(lineas.map((l) => l.productoId)).toEqual(["p1", null]);
  });

  // Antes, elegir un artículo en el pedido de venta fallaba (buscaba el cliente en «f_cli»).
  it("el pedido de venta envía el artículo de cada línea", async () => {
    ui.responder("/pedidos-venta", (p) => (p.metodo === "POST" ? { estado: 201, cuerpo: { id: "pv1" } } : { cuerpo: [] }));
    await ui.win.modalPedidoVenta();
    await ui.esperar();
    (ui.doc.getElementById("pv_cli") as HTMLInputElement).value = "c1";
    await ui.win.facLineaProd(0, "p1");
    await ui.esperar();

    await aceptar();

    const lineas = cuerpo("POST", "/pedidos-venta")?.lineas as Array<Record<string, unknown>>;
    expect(lineas[0]).toMatchObject({ productoId: "p1", cantidad: 1 });
  });
});

describe("Interfaz clásica: rectificativa con todas las líneas", () => {
  beforeEach(() => {
    ui.responder("/facturas/f1", { cuerpo: FACTURA });
    ui.responder("/facturas/f1/rectificar", { estado: 201, cuerpo: { id: "r1" } });
  });

  it("parte de todas las líneas de la original, con su IVA y su artículo", async () => {
    await ui.win.modalRectificar("f1");
    expect(ui.tituloModal()).toBe("Rectificar FA2026-7");
    expect((ui.doc.getElementById("rc_desc_1") as HTMLInputElement).value).toBe("Portes");
    expect((ui.doc.getElementById("rc_iva_1") as HTMLSelectElement).value).toBe("IVA10");

    (ui.doc.getElementById("rc_causa") as HTMLSelectElement).value = "CambioDePrecio";
    (ui.doc.getElementById("rc_motivo") as HTMLInputElement).value = "Precio pactado";
    const precio = ui.doc.getElementById("rc_prec_0") as HTMLInputElement;
    precio.value = "18";
    precio.dispatchEvent(new ui.win.Event("input", { bubbles: true }));
    expect(ui.doc.getElementById("rc_total")?.textContent).toContain("327,80"); // 180·1,21 + 100·1,10

    await aceptar();

    expect(cuerpo("POST", "/facturas/f1/rectificar")).toEqual({
      causa: "CambioDePrecio",
      motivo: "Precio pactado",
      lineas: [
        { productoId: "p1", descripcion: "Saco de pienso", cantidad: 10, precioUnitario: 18, porcentajeDescuento: 0, codigoIva: "IVA21" },
        { productoId: null, descripcion: "Portes", cantidad: 1, precioUnitario: 100, porcentajeDescuento: 0, codigoIva: "IVA10" },
      ],
    });
  });

  it("se puede quitar una línea de la rectificativa", async () => {
    await ui.win.modalRectificar("f1");
    ui.win.rcQuitar(1);
    await aceptar();
    expect(cuerpo("POST", "/facturas/f1/rectificar")).toBeUndefined(); // hay que decir por qué
    (ui.doc.getElementById("rc_causa") as HTMLSelectElement).value = "ErrorImporte";

    await aceptar();

    const lineas = cuerpo("POST", "/facturas/f1/rectificar")?.lineas as unknown[];
    expect(lineas).toHaveLength(1);
  });
});

describe("Interfaz clásica: cobros y anulación desde la ficha de la factura", () => {
  let movimientos: unknown[];

  beforeEach(() => {
    movimientos = [{ id: "m1", sentido: "Cobro", importe: 50, fecha: "2026-12-05", metodo: "Transferencia" }];
    ui.responder("/facturas/f1", { cuerpo: FACTURA });
    ui.responder("/facturas/f1/saldo", () => ({ cuerpo: { total: 363, liquidado: movimientos.length ? 50 : 0, pendiente: movimientos.length ? 313 : 363, estado: "Parcial", movimientos } }));
    ui.responder("/tesoreria/movimientos/m1", () => {
      movimientos = [];
      return { estado: 204 };
    });
    ui.win.confirm = () => true;
  });

  it("lista los cobros y deshace uno", async () => {
    await ui.win.abrirFactura("f1");
    const cobros = ui.doc.getElementById("fac_cobros") as HTMLElement;
    expect(cobros.textContent).toContain("Transferencia");
    expect(cobros.textContent).toContain("313");

    await ui.win.deshacerCobro("m1", "f1");
    await ui.esperar();

    expect(ui.peticiones.some((p) => p.metodo === "DELETE" && p.url === "/tesoreria/movimientos/m1")).toBe(true);
    expect((ui.doc.getElementById("fac_cobros") as HTMLElement).textContent).toContain("Sin cobros registrados.");
  });

  it("ofrece anular la factura y envía el motivo", async () => {
    ui.responder("/facturas/f1/anular", { cuerpo: { ...FACTURA, estado: "Anulada" } });
    await ui.win.abrirFactura("f1");
    const boton = [...ui.doc.querySelectorAll("#modalBody button")].find((b) => b.textContent === "Anular…") as HTMLButtonElement;
    expect(boton).toBeTruthy();
    boton.click();
    expect(ui.tituloModal()).toBe("Anular FA2026-7");

    (ui.doc.getElementById("an_motivo") as HTMLInputElement).value = "Duplicada";
    await aceptar();

    expect(cuerpo("POST", "/facturas/f1/anular")).toEqual({ motivo: "Duplicada" });
  });

  it("una rectificativa no se anula: se corrige con otra", async () => {
    ui.responder("/facturas/f1", { cuerpo: { ...FACTURA, tipo: "Rectificativa" } });
    await ui.win.abrirFactura("f1");
    const botones = [...ui.doc.querySelectorAll("#modalBody button")].map((b) => b.textContent);
    expect(botones).not.toContain("Anular…");
    expect(botones).toContain("Rectificar");
  });
});
