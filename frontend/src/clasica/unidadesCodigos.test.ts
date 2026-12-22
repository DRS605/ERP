// Interfaz clásica: unidades de compra y códigos de barras. El punto de venta añade las unidades de la caja que se lee
// y manda el artículo en el ticket (sin él no se descontaban existencias), y las compras se piden en su unidad.
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import { cargarInterfazClasica, type InterfazClasica } from "../test/interfazClasica";

const EAN = "8412345678905";
const DUN = "18412345678902";
const AGUA = {
  id: "p1", nombre: "Agua 1,5 l", referencia: "AGUA", precioUnitario: 0.6, precioCompra: 0.25, codigoIva: "IVA10", porcentajeIva: 10, tipo: "Bien",
  seVende: true, seCompra: true, unidad: "ud", unidadCompra: "caja", factorCompra: 6,
  unidades: [{ unidad: "caja", factor: 6 }, { unidad: "palé", factor: 480 }],
  codigosBarras: [{ codigo: EAN, unidad: null, factor: 1, principal: true }, { codigo: DUN, unidad: "caja", factor: 6, principal: false }],
};
const PAN = { id: "p2", nombre: "Pan de molde", referencia: "PAN-2", precioUnitario: 1.35, precioCompra: 0.7, codigoIva: "IVA4", porcentajeIva: 4, tipo: "Bien", seVende: true, seCompra: true, unidad: "ud", codigosBarras: [] };

let ui: InterfazClasica;
const evaluar = <T,>(codigo: string) => (ui.win as unknown as { eval: (c: string) => T }).eval(codigo);
const texto = (selector: string) => (ui.doc.querySelector(selector)?.textContent ?? "").replace(/\s+/g, " ").trim();
const campo = <T extends HTMLElement = HTMLInputElement>(selector: string) => ui.doc.querySelector(selector) as unknown as T;

beforeEach(() => {
  ui = cargarInterfazClasica();
  ui.iniciarSesion();
  ui.responder("/productos", { cuerpo: [AGUA, PAN] });
  ui.responder(/^\/productos\/por-codigo/, (p) => {
    const codigo = new URL(p.url, "http://x").searchParams.get("codigo");
    if (codigo === DUN) return { cuerpo: { producto: AGUA, unidad: "caja", factor: 6, cantidad: 6 } };
    if (codigo === EAN || codigo === "AGUA") return { cuerpo: { producto: AGUA, unidad: "ud", factor: 1, cantidad: 1 } };
    return { estado: 404, cuerpo: { title: "Ningún artículo tiene ese código.", codigo: "codigo.no_encontrado" } };
  });
});
afterEach(() => {
  expect(ui.errores).toEqual([]);
  ui.cerrar();
});

describe("Interfaz clásica: punto de venta", () => {
  const carrito = () => evaluar<{ productoId: string; cantidad: number }[]>("tpvCart").map((l) => [l.productoId, l.cantidad]);
  const leer = async (codigo: string) => {
    const inp = campo("#tpvBuscar");
    inp.value = codigo;
    inp.dispatchEvent(new ui.win.KeyboardEvent("keydown", { key: "Enter", bubbles: true }));
    await ui.esperar();
  };
  beforeEach(async () => {
    await ui.win.vTpv();
    await ui.esperar();
  });

  it("leer la botella añade una y leer la caja añade seis", async () => {
    await leer(EAN);
    await leer(DUN);
    expect(carrito()).toEqual([["p1", 7]]);
    expect(ui.textoToast()).toBe("Añadido: Agua 1,5 l · caja de 6");
    expect(campo("#tpvBuscar").value).toBe("");
  });

  it("por nombre, Intro añade si solo hay uno; un código desconocido avisa y no añade nada", async () => {
    await leer("pan de");
    expect(carrito()).toEqual([["p2", 1]]);
    await leer("4006381333931");
    expect(carrito()).toEqual([["p2", 1]]);
    expect(ui.textoToast()).toBe("Ningún artículo tiene el código 4006381333931.");
  });

  it("el buscador encuentra por el código de la caja", () => {
    campo("#tpvBuscar").value = DUN;
    ui.win.tpvPintarResultados();
    expect(texto("#tpvResultados")).toContain("Agua 1,5 l");
    expect(texto("#tpvResultados")).not.toContain("Pan de molde");
  });

  it("el ticket lleva el artículo de cada línea, para que descuente existencias", async () => {
    ui.responder("/tickets", { estado: 201, cuerpo: { id: "t1", numeroCompleto: "T2026/000001", total: 3.96 } });
    ui.responder("/cobros", { estado: 201, cuerpo: {} });
    ui.responder("/facturas/t1", { cuerpo: { id: "t1", numeroCompleto: "T2026/000001", fechaEmision: "2026-12-21", lineas: [] } });
    await leer(DUN);
    await ui.win.tpvCobrar();
    await ui.esperar();
    const enviado = ui.peticiones.find((p) => p.metodo === "POST" && p.url === "/tickets")?.cuerpo as { lineas: unknown[] };
    expect(enviado.lineas).toEqual([{ productoId: "p1", descripcion: "Agua 1,5 l", cantidad: 6, precioUnitario: 0.6, porcentajeDescuento: 0, codigoIva: "IVA10" }]);
  });
});

describe("Interfaz clásica: compras en la unidad del artículo", () => {
  const elegir = (id: string) => {
    const sel = campo<HTMLSelectElement>("#ped_lineas .lp-prod");
    sel.value = id;
    ui.win.pedLineaProd(sel);
  };
  const cambiarUnidad = (u: string) => {
    const sel = campo<HTMLSelectElement>("#ped_lineas .lp-unidad");
    sel.value = u;
    ui.win.pedLineaUnidad(sel);
  };
  const precio = () => campo("#ped_lineas .lp-prec").value;

  beforeEach(() => ui.responder("/proveedores", { cuerpo: [{ id: "pr1", nombre: "Manantiales SA", activo: true }] }));

  it("al elegir el artículo propone su unidad de compra con su precio, y cambiarla lo convierte", async () => {
    await ui.win.modalPedido();
    await ui.esperar();
    expect(campo<HTMLSelectElement>("#ped_lineas .lp-unidad").disabled).toBe(true);
    elegir("p1");
    const unidad = campo<HTMLSelectElement>("#ped_lineas .lp-unidad");
    expect([...unidad.options].map((o) => o.textContent)).toEqual(["ud", "caja (6 ud)", "palé (480 ud)"]);
    expect([unidad.value, precio()]).toEqual(["caja", "1.5"]);
    cambiarUnidad("palé");
    expect(precio()).toBe("120");
    cambiarUnidad("ud");
    expect(precio()).toBe("0.25");
  });

  it("leído con el código de la botella, la línea va en botellas", async () => {
    await ui.win.modalPedido();
    await ui.esperar();
    evaluar(`window._comboTecleado=${JSON.stringify(EAN)}`);
    elegir("p1");
    expect([campo<HTMLSelectElement>("#ped_lineas .lp-unidad").value, precio()]).toEqual(["ud", "0.25"]);
  });

  it("la reposición pide en cajas lo que falta en unidades y el pedido viaja con su unidad", async () => {
    ui.responder("/compras/pedidos", (p) => (p.metodo === "POST" ? { estado: 201, cuerpo: { id: "pc1" } } : { cuerpo: [] }));
    evaluar(`window._repos=${JSON.stringify([{ productoId: "p1", nombre: "Agua 1,5 l", unidad: "ud", cantidadSugerida: 20, precioCompra: 0.25, unidadCompra: "caja", factorCompra: 6, cantidadCompra: 4, precioUnidadCompra: 1.5, proveedorHabitualId: "pr1" }])}`);
    ui.responder("/compras/sugerencias/proveedor/pr1/articulos", { cuerpo: [] });
    ui.responder(/^\/compras\/precio\?/, { cuerpo: { unidad: "caja", factor: 6, precio: 1.8, descuento: 10, descuento2: 5 } });
    ui.win.reposPedir(0);
    await ui.esperar();
    await ui.esperar();
    await ui.esperar();
    (ui.doc.getElementById("modalOk") as HTMLButtonElement).click();
    await ui.esperar();
    const pedido = ui.peticiones.find((p) => p.metodo === "POST" && p.url === "/compras/pedidos")?.cuerpo as { proveedorId: string; proveedorTexto: string | null; lineas: Record<string, unknown>[] };
    // Antes el identificador del proveedor recomendado caía en la casilla del nombre.
    expect([pedido.proveedorId, pedido.proveedorTexto]).toEqual(["pr1", null]);
    expect(pedido.lineas[0]).toMatchObject({ productoId: "p1", cantidad: 4, unidad: "caja", precioUnitario: 1.8, descuento: 10, descuento2: 5 });
  });
});

describe("Interfaz clásica: buscador de artículo de las líneas y maestro", () => {
  it("una línea de venta elegida por el código de la caja lleva sus unidades", async () => {
    ui.responder("/clientes", { cuerpo: [{ id: "c1", nombre: "Mercados Levante" }] });
    await ui.win.modalPedidoVenta();
    await ui.esperar();
    const opciones = evaluar<{ v: string; b: string }[]>("_comboData['prod']");
    expect(opciones[0]).toMatchObject({ v: "p1", b: `${EAN} ${DUN}` });
    evaluar(`window._comboTecleado=${JSON.stringify(DUN)}`);
    await ui.win.facLineaProd(0, "p1");
    await ui.esperar();
    expect(evaluar<{ cantidad: number }[]>("_facLineas")[0].cantidad).toBe(6);
  });

  it("el maestro de unidades está en Catálogo y abre la ficha React", async () => {
    ui.responder("/unidades-medida", { cuerpo: [
      { id: "u1", codigo: "ud", nombre: "Unidad", sinonimos: "uds, unidades", magnitud: "Unidades", codigoEdi: "C62", estandar: true, porDefecto: true, activa: true, articulos: 12 },
      { id: "u2", codigo: "barqueta", nombre: "Barqueta", sinonimos: "", magnitud: "Envase", codigoEdi: null, estandar: false, porDefecto: false, activa: false, articulos: 0 },
    ] });
    await ui.win.vCfg("cfg_unidades");
    await ui.esperar();
    const filas = [...ui.doc.querySelectorAll("table.lista-limpia tbody tr")].map((f) => (f.textContent ?? "").replace(/\s+/g, " "));
    expect(filas[0]).toContain("De los artículos nuevos");
    expect(filas[1]).toContain("De baja");
    ui.win.modalUnidadMedida("u2");
    const marco = ui.doc.querySelector("iframe.ficha-react") as HTMLIFrameElement;
    expect([marco.getAttribute("src"), marco.title]).toEqual(["/app/ficha/unidad-medida/u2", "Ficha de la unidad de medida"]);
  });
});
