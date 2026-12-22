// Interfaz clásica: factura, presupuesto, pedido y punto de venta llevan el precio y el descuento que le tocan al cliente,
// dicen de dónde salen y no dejan cambiarlos cuando su tarifa no lo permite.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

type Pedida = { productoId: string; cantidad: number };
type Precio = Record<string, unknown>;
const PIENSO = { id: "p1", nombre: "Pienso", referencia: "PIE", precioUnitario: 20, codigoIva: "IVA21", porcentajeIva: 21, tipo: "Bien", seVende: true, codigosBarras: [] };
const precioDe = (base: Precio): Precio => ({
  origen: "Tarifa", tarifaNombre: "Mayorista", ambito: "Articulo", sobre: null, precioSinDescuento: 20, descuentoPorcentaje: 0, precio: 20,
  permiteCambiar: true, cantidadDesde: 0, hasta: null, faltaCambio: null, ...base,
});

let ui: InterfazClasica;
let tarifar: (clienteId: string | null, l: Pedida, fecha: string | null) => Precio;
const evaluar = <T,>(codigo: string) => (ui.win as unknown as { eval: (c: string) => T }).eval(codigo);
const campo = <T extends HTMLElement = HTMLInputElement>(id: string) => ui.doc.getElementById(id) as unknown as T;
const texto = (id: string) => (campo<HTMLElement>(id)?.textContent ?? "").replace(/\s+/g, " ").trim();
const enviado = (url: string, metodo = "POST") =>
  ui.peticiones.find((p) => p.metodo === metodo && p.url === url)?.cuerpo as Record<string, unknown> & { lineas: Record<string, unknown>[] };
const linea = (i = 0) => [campo(`fac_p_${i}`).value, campo(`fac_d_${i}`).value];
const escribir = (id: string, valor: string) => {
  campo(id).value = valor;
  campo(id).dispatchEvent(new ui.win.Event("input", { bubbles: true }));
};
const cantidad = async (i: number, valor: string) => {
  const inp = ui.doc.querySelectorAll<HTMLInputElement>('input[oninput^="facCantidad("]')[i];
  inp.value = valor;
  inp.dispatchEvent(new ui.win.Event("input", { bubbles: true }));
  await new Promise((r) => setTimeout(r, 300));
  await ui.esperar();
};
const elegir = async (combo: string, id: string, alElegir: string) => {
  evaluar(`comboSet(${JSON.stringify(combo)}, ${JSON.stringify(id)}); ${alElegir}`);
  await ui.esperar();
};

beforeEach(() => {
  ui = cargarInterfazClasica();
  ui.iniciarSesion();
  tarifar = (clienteId, l) =>
    precioDe(clienteId === "c1" ? { origen: "Cliente", precioSinDescuento: 18, descuentoPorcentaje: l.cantidad >= 100 ? 10 : 0, cantidadDesde: l.cantidad >= 100 ? 100 : 0 } : { origen: "Ficha" });
  ui.responder("/clientes", { cuerpo: [{ id: "c1", nombre: "Granja Sur", activo: true }, { id: "c2", nombre: "Tienda Norte", activo: true, recargoEquivalencia: true }] });
  ui.responder("/productos", { cuerpo: [PIENSO] });
  ui.responder("/precios-venta", (p) => {
    const c = p.cuerpo as { clienteId: string | null; fecha: string | null; lineas: Pedida[] };
    return { cuerpo: c.lineas.map((l) => tarifar(c.clienteId, l, c.fecha)) };
  });
  for (const ruta of ["/facturas", "/presupuestos", "/pedidos-venta"])
    ui.responder(ruta, (p) => (p.metodo === "POST" ? { estado: 201, cuerpo: { id: "x1", numeroCompleto: "X-1", estado: "Emitida" } } : { cuerpo: [] }));
});
afterEach(() => {
  expect(ui.errores).toEqual([]);
  ui.cerrar();
});
const aceptar = async () => {
  campo<HTMLButtonElement>("modalOk").click();
  await ui.esperar();
};

describe("Interfaz clásica: el precio del cliente en las líneas", () => {
  it("cambia con el cliente y con la cantidad, y dice de dónde sale", async () => {
    await ui.win.modalFactura();
    await ui.esperar();
    await ui.win.facLineaProd(0, "p1");
    expect(linea()).toEqual(["20", "0"]);
    expect(texto("fac_n_0")).toBe("Precio de la ficha del artículo");
    await elegir("f_cli", "c1", "facClientePick()");
    expect(linea()).toEqual(["18", "0"]);
    expect(texto("fac_n_0")).toBe("Precio especial del cliente");
    await cantidad(0, "100");
    expect(linea()).toEqual(["18", "10"]);
    expect(texto("fac_n_0")).toBe("Precio especial del cliente, desde 100");
    await aceptar();
    expect(enviado("/facturas").lineas[0]).toMatchObject({ productoId: "p1", cantidad: 100, precioUnitario: null, porcentajeDescuento: null });
  });

  it("el precio puesto a mano se respeta al cambiar la cantidad y se puede volver al suyo", async () => {
    await ui.win.modalFactura();
    await ui.esperar();
    await elegir("f_cli", "c1", "facClientePick()");
    await ui.win.facLineaProd(0, "p1");
    escribir("fac_p_0", "17.5");
    expect(texto("fac_n_0")).toContain("Precio especial del cliente: 18,00 €");
    await cantidad(0, "5");
    expect(linea()).toEqual(["17.5", "0"]);
    ui.boton("Poner su precio").click();
    expect(linea()).toEqual(["18", "0"]);
    escribir("fac_p_0", "17.123456");
    await aceptar();
    expect(enviado("/facturas").lineas[0]).toMatchObject({ precioUnitario: 17.123456, porcentajeDescuento: 0 });
  });

  it("si su tarifa no deja cambiarlo, ni se escribe ni se pacta por otra unidad", async () => {
    tarifar = () => precioDe({ precioSinDescuento: 19, permiteCambiar: false });
    await ui.win.modalPedidoVenta();
    await ui.esperar();
    await elegir("pv_cli", "c2", "facPrecios()");
    await ui.win.facLineaProd(0, "p1");
    expect([campo("fac_p_0").disabled, campo("fac_d_0").disabled]).toEqual([true, true]);
    ui.win.facPrecioUnidad(0);
    expect(ui.textoToast()).toBe("Su tarifa no deja cambiar el precio en los documentos.");
    // Una línea sin artículo sigue siendo libre.
    ui.win.facLineaAdd?.();
    expect(linea()).toEqual(["19", "0"]);
  });

  it("al cambiar un presupuesto, sus líneas conservan artículo, precio y fecha aunque la tarifa sea otra", async () => {
    ui.responder("/presupuestos/pr1", { cuerpo: { id: "pr1" } });
    const fechas: (string | null)[] = [];
    tarifar = (_c, _l, fecha) => {
      fechas.push(fecha);
      return precioDe({ precioSinDescuento: 25, permiteCambiar: false });
    };
    await ui.win.modalPresupuestoVenta({
      id: "pr1", numeroCompleto: "P-1", clienteId: "c1", fecha: "2026-11-01", validez: "2026-11-21",
      lineas: [{ productoId: "p1", descripcion: "Pienso", cantidad: 3, precioUnitario: 21, porcentajeDescuento: 5, codigoIva: "IVA21" }],
    });
    await ui.esperar();
    expect(linea()).toEqual(["21", "5"]);
    expect(campo<HTMLSelectElement>("f_validez").value).toBe("20");
    expect(new Set(fechas)).toEqual(new Set(["2026-11-01"]));
    await aceptar();
    const cuerpo = ui.peticiones.find((p) => p.url.startsWith("/presupuestos/pr1") && p.metodo !== "GET")?.cuerpo as { lineas: Record<string, unknown>[] };
    expect(cuerpo.lineas[0]).toMatchObject({ productoId: "p1", precioUnitario: 21, porcentajeDescuento: 5 });
  });

  it("si llegan tarde los precios del cliente anterior, no pisan los del actual", async () => {
    await ui.win.modalFactura();
    await ui.esperar();
    await ui.win.facLineaProd(0, "p1");
    evaluar('comboSet("f_cli","c1"); facPrecios(); comboSet("f_cli","c2"); facPrecios();');
    await ui.esperar();
    expect(linea()).toEqual(["20", "0"]);
  });
});

describe("Interfaz clásica: el precio del cliente en el punto de venta", () => {
  beforeEach(async () => {
    await ui.win.vTpv();
    await ui.esperar();
    ui.responder("/tickets", { estado: 201, cuerpo: { id: "t1", numeroCompleto: "T-1", total: 1 } });
    ui.responder("/cobros", { estado: 201, cuerpo: {} });
    ui.responder("/facturas/t1", { cuerpo: { id: "t1", numeroCompleto: "T-1", fechaEmision: "2026-12-22", lineas: [] } });
  });
  const elegirCliente = (id: string) => elegir("tpvCli", id, `tpvElegirCliente(${JSON.stringify(id)})`);
  const carrito = () => texto("tpvCart").replace(/\u00a0/g, " ");

  it("la tarjeta y el carrito cambian al elegir cliente, y el ticket va a su nombre con su descuento", async () => {
    expect(texto("tpvResultados")).toContain("24,20 €");
    ui.win.tpvAdd("p1", 100);
    await ui.esperar();
    await elegirCliente("c1");
    expect(texto("tpvResultados")).toContain("21,78 €");
    // 21,78 € de etiqueta × 100 − 10 %
    expect(carrito()).toContain("21,78 € −10 % · IVA 21 % · precio del cliente");
    expect(evaluar<{ total: number }>("tpvTotales()").total).toBe(1960.2);
    await ui.win.tpvCobrar();
    await ui.esperar();
    expect(enviado("/tickets")).toEqual({
      clienteId: "c1",
      lineas: [{ productoId: "p1", descripcion: "Pienso", cantidad: 100, precioUnitario: 18, porcentajeDescuento: 10, codigoIva: "IVA21" }],
    });
    // El siguiente empieza sin cliente.
    expect([evaluar("tpvCliente"), campo("tpvCli").value]).toEqual(["", ""]);
  });

  it("si el precio cambia mientras tanto, enseña el total nuevo en lugar de cobrar", async () => {
    ui.win.tpvAdd("p1");
    await ui.esperar();
    tarifar = () => precioDe({ precioSinDescuento: 30 });
    await ui.win.tpvCobrar();
    await ui.esperar();
    expect(enviado("/tickets")).toBeUndefined();
    expect(ui.textoToast()).toContain("Han cambiado los precios: el total es 36,30");
    await ui.win.tpvCobrar();
    await ui.esperar();
    expect(enviado("/tickets").lineas[0].precioUnitario).toBe(30);
  });

  it("si no se pueden leer los precios, no cobra", async () => {
    ui.win.tpvAdd("p1");
    await ui.esperar();
    ui.responder("/precios-venta", { estado: 500, cuerpo: { title: "Fallo" } });
    await ui.win.tpvCobrar();
    await ui.esperar();
    expect(enviado("/tickets")).toBeUndefined();
    expect(evaluar<unknown[]>("tpvCart")).toHaveLength(1);
  });

  it("el ticket impreso dice el descuento y a quién se vende", () => {
    evaluar(`window._html=ticketHtml(${JSON.stringify({
      id: "t1", numeroCompleto: "T-1", fechaEmision: "2026-12-22", clienteId: "c1", clienteNombre: "Granja Sur", clienteNif: "B12345674",
      baseImponible: 1620, cuotaIva: 340.2, recargoTotal: 0, total: 1960.2,
      lineas: [{ descripcion: "Pienso", cantidad: 100, precioUnitario: 18, porcentajeDescuento: 10, codigoIva: "IVA21", porcentajeIva: 21, base: 1620, cuotaIva: 340.2, total: 1960.2 }],
    })},{razonSocial:"Demo SL"})`);
    const html = evaluar<string>("window._html").replace(/\u00a0/g, " ");
    expect(html).toContain("21,78 € · dto. 10 %");
    expect(html).toContain("Granja Sur · NIF B12345674");
    expect(html).not.toContain("Recargo de equivalencia");
  });
});
