// Interfaz clásica: el impuesto de los envases de plástico en el total de la factura, lo que avisan el presupuesto y el pedido, el
// ticket, y la línea que no se repite al copiar o rectificar.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const BANDEJA = { id: "p1", nombre: "Bandeja", referencia: "BAN", precioUnitario: 0.3, codigoIva: "IVA21", porcentajeIva: 21, tipo: "Bien", seVende: true, codigosBarras: [] };
const PRECIO = { origen: "Catalogo", tarifaNombre: null, ambito: null, sobre: null, precioSinDescuento: 0.3, descuentoPorcentaje: 0, precio: 0.3, permiteCambiar: true, cantidadDesde: 0, hasta: null, faltaCambio: null, kgPlastico: 0.02 };
const MENCION = "Impuesto especial sobre los envases de plástico no reutilizables (Ley 7/2022): 1 kg exentos.";
const FACTURA = {
  id: "f1", numeroCompleto: "FA-1", clienteId: "c1", clienteNombre: "Granja Sur", tipo: "Ordinaria", estado: "Emitida", fechaEmision: "2026-12-01", fechaVencimiento: "2026-12-01", baseImponible: 309, cuotaIva: 64.89, total: 373.89,
  mencionPlastico: MENCION, lineas: [
    { productoId: "p1", descripcion: "Bandeja", cantidad: 1000, precioUnitario: 0.3, porcentajeDescuento: 0, codigoIva: "IVA21", porcentajeIva: 21, base: 300, cuotaIva: 63, esImpuestoPlastico: false,
      plastico: [{ articulo: "Bandeja", kgNoReciclado: 0.02, regimen: "Sujeto", fabricado: true }] },
    { productoId: null, descripcion: "Impuesto (kg)", cantidad: 20, precioUnitario: 0.45, porcentajeDescuento: 0, codigoIva: "IVA21", porcentajeIva: 21, base: 9, cuotaIva: 1.89, esImpuestoPlastico: true, plastico: null },
  ],
};

let ui: InterfazClasica;
const evaluar = <T,>(codigo: string) => (ui.win as unknown as { eval: (c: string) => T }).eval(codigo);
const texto = (id: string) => (ui.doc.getElementById(id)?.textContent ?? "").replace(/\s+/g, " ").trim();

beforeEach(() => {
  ui = cargarInterfazClasica();
  ui.iniciarSesion();
  ui.responder("/clientes", { cuerpo: [{ id: "c1", nombre: "Granja Sur", activo: true }] });
  ui.responder("/productos", { cuerpo: [BANDEJA] });
  ui.responder("/impuestos", { cuerpo: [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2 }] });
  ui.responder("/precios-venta", (p) => ({ cuerpo: (p.cuerpo as { lineas: unknown[] }).lineas.map(() => PRECIO) }));
  ui.responder("/facturas/f1", { cuerpo: FACTURA });
  for (const ruta of ["/facturas", "/presupuestos", "/pedidos-venta"]) ui.responder(ruta, { cuerpo: [] });
});
afterEach(() => {
  expect(ui.errores).toEqual([]);
  ui.cerrar();
});

describe("Interfaz clásica: el impuesto de los envases de plástico", () => {
  it("suma en la factura y se avisa en el pedido", async () => {
    await ui.win.modalFactura();
    await ui.esperar();
    await ui.win.facLineaProd(0, "p1");
    evaluar("_facLineas[0].cantidad=1000; facTotal()");
    expect(texto("f_total")).toContain("Base 309,00 € · IVA 64,89 € · Total 373,89 €");
    expect(texto("f_total")).toContain("La base incluye 9,00 € del impuesto de los envases de plástico");
    expect(texto("f_totales")).toContain("Total373,89 €");
    // Redondea línea a línea, como el servidor: 0,1536 son 0,15 de base, y los 0,02 kg de plástico, 0,01 de impuesto.
    evaluar("_facLineas[0].cantidad=1; _facLineas[0].precio=0.16; _facLineas[0].dto=4; facTotal()");
    expect(texto("f_total")).toContain("Base 0,16 € · IVA 0,03 € · Total 0,19 €");

    await ui.win.modalPedidoVenta();
    await ui.esperar();
    await ui.win.facLineaProd(0, "p1");
    evaluar("_facLineas[0].cantidad=1000; facTotal()");
    expect(texto("f_total")).toContain("Total 363,00 €");
    expect(texto("f_total")).toContain("En la factura se añaden 9,00 € del impuesto de los envases de plástico");
  });

  it("al copiar o rectificar una factura se quita la línea que traía", async () => {
    await ui.win.duplicarFactura("f1");
    await ui.esperar();
    expect(evaluar<number>("_facLineas.length")).toBe(1);

    await ui.win.modalRectificar("f1");
    await ui.esperar();
    expect(evaluar<number>("_rcLineas.length")).toBe(1);
    expect(texto("rc_total")).toBe("Total corregido (sin recargo ni retención): 373,89 €, con 9,00 € del impuesto de los envases de plástico");
  });

  it("el ticket impreso dice lo que lleva dentro", () => {
    expect(evaluar<string>(`ticketHtml(${JSON.stringify(FACTURA)}, null)`)).toContain(MENCION);
  });
});
