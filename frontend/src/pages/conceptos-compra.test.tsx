// C2 en React: los conceptos adicionales de un pedido de compra, de una línea o de todo el pedido, hasta la factura del proveedor.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { CONCEPTOS_COMPRA } from "../lib/cargosDefecto";
import type { ConceptoCompra } from "../lib/conceptosCompra";
import type { Pedido } from "../lib/pedidosCompra";
import { lineaCompra, pedidoCompra, rutasDePedidos } from "../lib/pedidosCompra.fixture";
import { CargosDefecto } from "./CargosDefecto";
import { PedidosCompra } from "./PedidosCompra";

const concepto = (id: string, nombre: string, valor: number, mas: Partial<ConceptoCompra> = {}): ConceptoCompra => ({
  id, concepto: nombre, valor, codigoIva: "IVA21", esAbono: false, calculo: "Importe", destino: "Aparte", reparto: "PorImporte", base: "Neto", porDefecto: false, cantidad: 1, importe: valor, enCoste: false, lineaId: null, ...mas,
});
const totales = (base: number) => ({ base, iva: base * 0.21, recargo: 0, total: base * 1.21, desglose: [{ codigoIva: "IVA21", nombre: "IVA general", porcentaje: 21, porcentajeRecargo: 0, base, cuota: base * 0.21, recargo: 0 }] });
const ENVASES = concepto("k1", "Envases", 1.5, { calculo: "PorBulto", cantidad: 10, importe: 15, lineaId: "l1", codigoIva: "IVA21" });
const PORTES = concepto("k2", "Portes", 40, { enCoste: true, cuenta: "624" });
const FLETE = concepto("k3", "Flete", 100, { destino: "SoloCoste", reparto: "PorKilos", acreedorId: "pr9", acreedorNombre: "Transportes Vega" });
const CON_CONCEPTOS = (mas: Partial<Pedido> = {}) => pedidoCompra({
  lineas: [lineaCompra("l1", "Tomate", { precioUnitario: 22, precioSinConceptos: 20, importe: 220, costeUnitario: 36, conceptos: [
    { concepto: "Selección", destino: "EnElPrecio", porUnidad: 2 }, { concepto: "Portes", destino: "Aparte", porUnidad: 4 }, { concepto: "Flete", destino: "SoloCoste", porUnidad: 10 }] })],
  conceptos: [ENVASES, PORTES, FLETE], netoLineas: 220, totales: totales(275), ...mas,
});
const PROVEEDOR = { id: "pr4", sujetoId: "s4", codigo: "4", nombre: "Hortofrutícola SL", regimenIva: "General", codigoIvaDefecto: null, divisa: null };

let datos: Record<string, unknown>;
/** Lo que calcula el servidor: lo que se le manda, con lo que suma. */
let calcular: (cuerpo: { lineas: { cantidad: number; precioUnitario: number }[]; conceptos: ConceptoCompra[] }) => unknown;
function montar(ruta: string, mas: Record<string, unknown> = {}) {
  datos = {
    ...rutasDePedidos(pedidoCompra()),
    "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2 }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, recargoEquivalencia: 1.4 }],
    "/proveedores/buscar": { elementos: [PROVEEDOR] }, "/proveedores/pr4": PROVEEDOR, "/proveedores": [PROVEEDOR, { id: "pr9", nombre: "Transportes Vega", codigo: "9", activo: true }],
    "/compras/pedidos/nuevo": { propuesta: { incoterm: null, portes: "NoAplica", transportista: null, formaPago: null, observaciones: null, divisa: null, plazoEntregaDias: null, fechaPrevista: null, pedidoMinimo: null, idioma: null, comprador: null }, abiertos: [], aviso: null },
    "/divisas/cambios": [{ codigo: "EUR", nombre: "Euro", simbolo: "€", decimales: 2, ultimo: null }, { codigo: "USD", nombre: "Dólar estadounidense", simbolo: "USD", decimales: 2, ultimo: { porEuro: 1.25, fecha: "2026-12-01" } }],
    "/divisas/USD/cambio": { divisa: "USD", porEuro: 1.25, fecha: "2026-12-01", tasaEur: 0.8 }, ...mas,
  };
  const router = createMemoryRouter([{ path: "/pedidos-compra/:id?", element: <PedidosCompra /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
}
const abierto = (p: Pedido, mas: Record<string, unknown> = {}) => montar("/pedidos-compra/pc1", { ...rutasDePedidos(p), ...mas });
beforeEach(() => {
  [get, post, put, del, archivo].forEach((f) => f.mockReset());
  permisos.sin = "";
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  calcular = ({ lineas, conceptos }) => {
    const neto = lineas.reduce((t, l) => t + l.cantidad * l.precioUnitario, 0);
    const suyos = conceptos.map((c) => ({ ...c, cantidad: 1, importe: (c.esAbono ? -1 : 1) * (c.calculo === "PorBulto" ? 10 * c.valor : c.valor) }));
    const aparte = suyos.filter((c) => c.destino === "Aparte").reduce((t, c) => t + c.importe, 0);
    return { lineas: lineas.map((l) => ({ ...l, importe: l.cantidad * l.precioUnitario, costeUnitario: l.precioUnitario, conceptos: [] })), conceptos: suyos, netoLineas: neto, totales: totales(neto + aparte), avisos: [] };
  };
  post.mockImplementation((r: string, cuerpo: Parameters<typeof calcular>[0]) => Promise.resolve(r === "/compras/conceptos/calcular" ? calcular(cuerpo) : pedidoCompra()));
  put.mockImplementation(() => Promise.resolve(CON_CONCEPTOS()));
});
const pulsar = (nombre: string | RegExp) => fireEvent.click(screen.getByRole("button", { name: nombre }));
const escribir = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const opciones = (etiqueta: string) => within(screen.getByLabelText(etiqueta)).getAllByRole("option").map((o) => o.textContent);
const total = (etiqueta: string) => screen.getByText(etiqueta).parentElement!;
const calculado = () => post.mock.calls.filter(([r]) => r === "/compras/conceptos/calcular").slice(-1)[0]?.[1] as { conceptos: Record<string, unknown>[]; [k: string]: unknown };

describe("Conceptos adicionales de un pedido de compra", () => {
  it("en uno nuevo se añaden a una línea o a todo el pedido, con el IVA de la línea o el del proveedor", async () => {
    montar("/pedidos-compra/nuevo?proveedor=pr4");
    fireEvent.click(await screen.findByRole("button", { name: "Línea sin artículo" }));
    escribir("Descripción de la línea 1", "Tomate");
    escribir("Cantidad de Tomate", "10");
    escribir("Precio de Tomate", "20");
    expect(total("Base imponible")).toHaveTextContent("200,00");
    expect(post).not.toHaveBeenCalled();

    pulsar("Añadir concepto a Tomate");
    escribir("Concepto 1 de Tomate", "Envases");
    escribir("Valor de Envases de Tomate", "1.5");
    escribir("Cálculo de Envases de Tomate", "PorBulto");
    expect(opciones("IVA de Envases de Tomate")[0]).toBe("Según línea");
    pulsar("+ Añadir concepto adicional");
    escribir("Concepto 1", "Portes");
    escribir("Valor de Portes", "40");
    expect(opciones("IVA de Portes")[0]).toBe("Según proveedor");
    expect(opciones("Destino Portes")).toEqual(["Línea aparte", "Incluido en el precio", "Coste de terceros"]);

    // Lo que se añade es parte de lo que cuesta la mercancía, si no se dice otra cosa.
    pulsar("Cuenta y coste de entrada de Portes");
    expect(screen.getByLabelText("Repercutir en el coste de entrada")).toBeChecked();
    expect(screen.queryByLabelText("Acreedor")).not.toBeInTheDocument();
    expect(screen.queryByText(/comisión/)).not.toBeInTheDocument();
    escribir("Cuenta contable", "624");

    pulsar("+ Añadir concepto adicional");
    escribir("Concepto 2", "Flete");
    escribir("Valor de Flete", "100");
    escribir("Destino Flete", "SoloCoste");
    await waitFor(() => expect(within(screen.getByRole("group", { name: "Acreedor de Flete" })).getByRole("option", { name: /Transportes Vega/ })).toBeInTheDocument());
    fireEvent.change(within(screen.getByRole("group", { name: "Acreedor de Flete" })).getByRole("combobox"), { target: { value: "pr9" } });
    expect(screen.queryByLabelText("IVA de Flete")).not.toBeInTheDocument();

    await waitFor(() => expect(total("Base imponible")).toHaveTextContent("255,00"));
    expect(total("Suma de las líneas")).toHaveTextContent("215,00");
    pulsar("Confirmar pedido");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos", expect.objectContaining({ confirmar: true })));
    const { conceptos } = post.mock.calls.find(([r]) => r === "/compras/pedidos")![1];
    expect(conceptos).toEqual([
      expect.objectContaining({ concepto: "Envases", valor: 1.5, calculo: "PorBulto", linea: 1, codigoIva: null, enCoste: true, acreedorId: null }),
      expect.objectContaining({ concepto: "Portes", valor: 40, linea: null, cuenta: "624", enCoste: true }),
      expect.objectContaining({ concepto: "Flete", valor: 100, destino: "SoloCoste", acreedorId: "pr9", enCoste: false, cuenta: null }),
    ]);
  });

  it("al cambiar uno guardado se manda el precio sin ellos y cada uno sigue siendo el mismo", async () => {
    abierto(CON_CONCEPTOS());
    expect(await screen.findByLabelText("Precio de Tomate")).toHaveValue(20);
    await waitFor(() => expect(calculado().pedidoId).toBe("pc1"));
    expect(calculado().conceptos.map((c) => [c.id, c.linea])).toEqual([["k1", 1], ["k2", null], ["k3", null]]);
    escribir("Valor de Portes", "35");
    pulsar("Quitar Flete");
    pulsar("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalled());
    const cuerpo = put.mock.calls[0][1];
    expect(cuerpo.lineas[0]).toMatchObject({ id: "l1", precioUnitario: 20 });
    expect(cuerpo.conceptos.map((c: ConceptoCompra) => [c.id, c.valor])).toEqual([["k1", 1.5], ["k2", 35]]);
  });

  it("dice en cuánto queda el precio, lo que cuesta al entrar y por qué no se puede calcular", async () => {
    calcular = () => ({
      lineas: [{ precioUnitario: 22, importe: 220, costeUnitario: 36, conceptos: CON_CONCEPTOS().lineas[0].conceptos }], conceptos: CON_CONCEPTOS().conceptos, netoLineas: 220, totales: totales(275), avisos: ["«Flete» se ha repartido por importe."],
    });
    abierto(CON_CONCEPTOS());
    expect(await screen.findByText(/Precio final/)).toHaveTextContent("Precio final 22,00 €: Selección +2,00 €. Coste de entrada 36,00 €: Portes +4,00 € y Flete +10,00 €.");
    expect(screen.getByText("«Flete» se ha repartido por importe.")).toBeInTheDocument();
    post.mockImplementation(() => Promise.reject(new Error("«Pepino» no tiene kilos en su ficha.")));
    escribir("Valor de Portes", "50");
    expect(await screen.findByText("«Pepino» no tiene kilos en su ficha.")).toBeInTheDocument();
  });

  it("lo facturado o repartido ya no se cambia, y lo nuevo no entra en el coste", async () => {
    abierto(CON_CONCEPTOS({
      conMovimiento: true, lineas: [lineaCompra("l1", "Tomate", { precioUnitario: 20, cantidadRecibida: 4, conMovimiento: true })],
      conceptos: [{ ...PORTES, facturado: true, fijado: true }, { ...FLETE, fijado: true }, concepto("k4", "Análisis", 5)],
    }));
    const conceptos = await screen.findByRole("region", { name: "Conceptos adicionales" });
    expect(conceptos).toHaveTextContent("Línea aparte · cuenta 624 · en el coste de entradaFacturado");
    expect(conceptos).toHaveTextContent("Coste de terceros · acreedor: Transportes VegaRepartido en recepciones");
    expect(screen.queryByLabelText("Valor de Portes")).not.toBeInTheDocument();
    expect(screen.getByLabelText("Valor de Análisis")).toHaveValue(5);
    pulsar("+ Añadir concepto adicional");
    pulsar("Cuenta y coste de entrada de el concepto 4");
    expect(screen.getByLabelText("Repercutir en el coste de entrada")).not.toBeChecked();
    pulsar("Guardar");
    await waitFor(() => expect(put.mock.calls[0]?.[1].conceptos.map((c: ConceptoCompra) => c.id)).toEqual(["k2", "k3", "k4"]));
  });

  it("quien solo consulta ve cada uno en su sitio", async () => {
    permisos.sin = "compra.gestionar";
    abierto(CON_CONCEPTOS());
    const tabla = await screen.findByRole("table", { name: "Líneas" });
    expect(tabla).toHaveTextContent("Incluye Selección +2,00 €. Coste de entrada 36,00 €: Portes +4,00 € y Flete +10,00 €");
    expect(within(tabla).getByText("Envases (10 bultos)").closest("tr")).toHaveTextContent("21%15,00");
    expect(screen.getByText(/^Coste de terceros/)).toHaveTextContent("Coste de terceros: Flete, 100,00 €.");
    expect(screen.getByText(/^Datos internos/)).toHaveTextContent("Datos internos: Portes, cuenta 624, en el coste de entrada; Flete, acreedor: Transportes Vega.");
    expect(total("Suma de las líneas")).toHaveTextContent("235,00");
    expect(total("Portes")).toHaveTextContent("40,00");
    expect(post).not.toHaveBeenCalled();
  });

  it("al repetir el pedido van con sus líneas, y en otra moneda se convierten", async () => {
    montar("/pedidos-compra/nuevo?copia=pc1", rutasDePedidos(CON_CONCEPTOS({ proveedorId: "pr4", conceptos: [{ ...ENVASES, facturado: true, fijado: true }, PORTES] })));
    expect(await screen.findByLabelText("Valor de Envases de Tomate")).toHaveValue(1.5);
    expect(screen.getByLabelText("Precio de Tomate")).toHaveValue(20);
    await screen.findByRole("option", { name: /USD/ });
    escribir("Divisa", "USD");
    await waitFor(() => expect(screen.getByLabelText("Valor de Portes")).toHaveValue(50));
    expect(screen.getByLabelText("Valor de Envases de Tomate")).toHaveValue(1.875);
    await waitFor(() => expect(calculado()).toMatchObject({ divisa: "USD", cambio: 1.25, pedidoId: null, proveedorId: "pr4" }));
    expect(calculado().conceptos.map((c) => [c.id, c.concepto, c.linea])).toEqual([[undefined, "Envases", 1], [undefined, "Portes", null]]);
  });

  it("al facturar se deja fuera el que no trae la factura", async () => {
    const propuesta = (portes: boolean) => ({
      porcentajeIrpf: 0, base: portes ? 260 : 220, cuota: portes ? 54.6 : 46.2, impuestos: [{ codigoIva: "IVA21", nombre: "IVA general", porcentaje: 21, base: portes ? 260 : 220, cuota: portes ? 54.6 : 46.2 }],
      conceptos: [{ id: "k1", concepto: "Envases", importe: 15, fijo: false, incluido: true }, { id: "k2", concepto: "Portes", importe: 40, fijo: true, incluido: portes }],
    });
    abierto(CON_CONCEPTOS({ lineas: [lineaCompra("l1", "Tomate", { cantidadRecibida: 10, pendienteRecibir: 0, conMovimiento: true })] }));
    get.mockImplementation((r: string) => Promise.resolve(r.includes("propuesta-factura") ? propuesta(!r.includes("sinConceptos=k2")) : datos[r.split("?")[0]] ?? []));
    fireEvent.click(await screen.findByRole("button", { name: "Facturar" }));
    const dialogo = await screen.findByRole("dialog");
    expect(await within(dialogo).findByLabelText("Envases · 15,00 €")).toBeDisabled();
    fireEvent.click(within(dialogo).getByLabelText("Portes · 40,00 €"));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/compras/pedidos/pc1/propuesta-factura?sinConceptos=k2"));
    await waitFor(() => expect(within(dialogo).getByRole("table")).toHaveTextContent("220,00"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar factura" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos/pc1/facturar", expect.objectContaining({ sinConceptos: ["k2"] })));
  });
});

describe("Los conceptos adicionales que la empresa añade siempre a un proveedor", () => {
  const DE_SIEMPRE = [
    { concepto: "Portes", valor: 40, codigoIva: null, esAbono: false, calculo: "Importe", destino: "Aparte", reparto: "PorImporte", base: "Neto", porDefecto: true, cuenta: "624", acreedorId: null, acreedorNombre: null, enCoste: true },
    { concepto: "Flete", valor: 100, codigoIva: null, esAbono: false, calculo: "Importe", destino: "SoloCoste", reparto: "PorKilos", base: "Neto", porDefecto: true, cuenta: null, acreedorId: "pr9", acreedorNombre: "Transportes Vega", enCoste: false },
  ];
  const GUARDADO = { ...DE_SIEMPRE[0], concepto: "Grúa", valor: 25, porDefecto: false, cuenta: null };
  const conSuyos = { "/compras/conceptos/proveedor/pr4": DE_SIEMPRE, "/compras/conceptos/guardados": [GUARDADO] };
  async function conLinea() {
    fireEvent.click(await screen.findByRole("button", { name: "Línea sin artículo" }));
    escribir("Descripción de la línea 1", "Tomate");
    escribir("Cantidad de Tomate", "10");
    escribir("Precio de Tomate", "20");
  }
  const pedidos = () => post.mock.calls.filter(([r]) => r === "/compras/pedidos").map(([, c]) => c as { conceptos: Record<string, unknown>[] | null });

  it("entran con el proveedor, se quitan los que no hagan falta y se eligen los guardados", async () => {
    montar("/pedidos-compra/nuevo?proveedor=pr4", conSuyos);
    await conLinea();
    expect(await screen.findByLabelText("Valor de Portes")).toHaveValue(40);
    expect(screen.getAllByText("Aplicación automática")).toHaveLength(2);
    expect(screen.getByLabelText("IVA de Portes")).toHaveValue("");
    pulsar("Quitar Flete");
    fireEvent.change(screen.getByLabelText("Añadir concepto guardado"), { target: { value: "0" } });
    await waitFor(() => expect(total("Base imponible")).toHaveTextContent("265,00"));
    pulsar("Confirmar pedido");
    await waitFor(() => expect(pedidos()).toHaveLength(1));
    expect(pedidos()[0].conceptos).toEqual([
      expect.objectContaining({ concepto: "Portes", valor: 40, codigoIva: null, cuenta: "624", enCoste: true, porDefecto: true }), expect.objectContaining({ concepto: "Grúa", valor: 25, enCoste: true, porDefecto: false }),
    ]);
  });

  it("al cambiar de proveedor salen los del anterior y se quedan los escritos", async () => {
    const OTRO = { ...PROVEEDOR, id: "pr5", sujetoId: "s5", codigo: "5", nombre: "Semillas del Sur" };
    montar("/pedidos-compra/nuevo?proveedor=pr4", { ...conSuyos, "/proveedores/buscar": { elementos: [OTRO] }, "/proveedores/pr5": OTRO, "/compras/conceptos/proveedor/pr5": [{ ...DE_SIEMPRE[0], concepto: "Embalaje", valor: 5 }] });
    await conLinea();
    await screen.findByLabelText("Valor de Portes");
    pulsar("+ Añadir concepto adicional");
    escribir("Concepto 3", "Seguro");
    pulsar("Cambiar");
    fireEvent.change(screen.getByLabelText("Proveedor"), { target: { value: "sem" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Semillas del Sur/ }));
    expect(await screen.findByLabelText("Valor de Embalaje")).toHaveValue(5);
    expect(screen.queryByLabelText("Valor de Portes")).not.toBeInTheDocument();
    expect(screen.getByLabelText("Valor de Seguro")).toBeInTheDocument();
  });

  it("si no se han podido leer, los pone el servidor", async () => {
    get.mockImplementation((r: string) => (r.startsWith("/compras/conceptos/proveedor") ? Promise.reject(new Error("Sin conexión")) : Promise.resolve(datos[r.split("?")[0]] ?? [])));
    montar("/pedidos-compra/nuevo?proveedor=pr4");
    await conLinea();
    pulsar("Confirmar pedido");
    await waitFor(() => expect(pedidos()).toHaveLength(1));
    expect(pedidos()[0].conceptos).toBeNull();
  });

  it("a quien vende sin ficha se le añaden los de todos los proveedores", async () => {
    montar("/pedidos-compra/nuevo", { "/compras/conceptos/proveedor/00000000-0000-0000-0000-000000000000": [DE_SIEMPRE[0]] });
    fireEvent.click(await screen.findByRole("button", { name: "Proveedor sin ficha" }));
    await conLinea();
    expect(await screen.findByLabelText("Valor de Portes")).toHaveValue(40);
  });
});

describe("El maestro de conceptos adicionales de compra", () => {
  const suyo = (id: string, mas: object) => ({
    id, concepto: "Portes", valor: 40, codigoIva: null, esAbono: false, calculo: "Importe", destino: "Aparte", reparto: "PorImporte", base: "Neto", activo: true, orden: 10, ambito: "Global", tipoProveedorDestino: null, proveedorDestinoId: null,
    conceptoEnIdiomas: {}, cuenta: null, acreedorId: null, acreedorNombre: null, enCoste: true, ...mas,
  });
  const LISTA = [suyo("d1", {}), suyo("d2", { concepto: "Flete", valor: 100, destino: "SoloCoste", orden: 20, ambito: "Proveedor", proveedorDestinoId: "pr4", acreedorId: "pr9", acreedorNombre: "Transportes Vega", enCoste: false })];
  function abrir(ruta: string) {
    montar("/otra", {});
    Object.assign(datos, { "/parametros/conceptos-compra": LISTA, "/parametros/conceptos-compra/d2": LISTA[1], "/tipos-tercero": [{ id: "t1", nombre: "Transitario", ambito: "Proveedor", activo: true }] });
    render(<ProveedorToast><RouterProvider router={createMemoryRouter([{ path: "/conceptos-compra/:id?", element: <CargosDefecto modulo={CONCEPTOS_COMPRA} /> }, { path: "*", element: <p>otra más</p> }], { initialEntries: [ruta] })} /></ProveedorToast>);
  }
  const mandado = (f: typeof post) => f.mock.calls.filter(([r]) => (r as string).startsWith("/parametros/conceptos-compra")).pop();

  it("la lista dice cuánto son, a quién se aplican, con qué IVA y si entran en el coste", async () => {
    abrir("/conceptos-compra");
    const fila = (texto: string) => screen.getByText(texto).closest("tr")!.textContent!.replace(/\u00a0/g, " ");
    await screen.findByText("Portes");
    expect(fila("Portes")).toContain("40,00 €Línea aparteSegún proveedor · En el coste de entradaTodos los proveedores");
    await waitFor(() => expect(fila("Flete")).toContain("100,00 €Coste de tercerosRepartido por importeProveedor: Hortofrutícola SLTransportes Vega"));
  });

  it("uno nuevo va por defecto en línea aparte, con el IVA del proveedor y en el coste de entrada", async () => {
    abrir("/conceptos-compra/nuevo");
    await screen.findByRole("heading", { name: "Nuevo concepto adicional" });
    await waitFor(() => expect(screen.getByLabelText("Orden de aplicación")).toHaveValue(30));
    escribir(/^Concepto(?! en)/, "Aduana");
    escribir(/^Valor/, "60");
    expect(opciones("Impuesto")[0]).toBe("Según proveedor");
    expect(opciones("Destino")).toEqual(["Línea aparte", "Incluido en el precio", "Coste de terceros"]);
    fireEvent.click(screen.getByRole("tab", { name: "Ámbito" }));
    expect(opciones("Aplicación")).toEqual(["Todos los proveedores", "Tipo de proveedor", "Proveedor", "Solo a petición"]);
    escribir("Aplicación", "TipoProveedor");
    pulsar("Guardar");
    expect(await screen.findByText("Selecciona el tipo de proveedor.")).toBeInTheDocument();
    escribir(/^Tipo de proveedor/, "Transitario");
    fireEvent.click(screen.getByRole("tab", { name: "Cuenta y coste de entrada" }));
    expect(screen.getByLabelText("Repercutir en el coste de entrada")).toBeChecked();
    escribir("Cuenta contable", "624");
    pulsar("Guardar");
    await waitFor(() => expect(mandado(post)?.[1]).toEqual({
      concepto: "Aduana", conceptoEnIdiomas: {}, valor: 60, calculo: "Importe", esAbono: false, destino: "Aparte", reparto: "PorImporte", base: "Neto", codigoIva: null, orden: 30, ambito: "TipoProveedor", tipoProveedorDestino: "Transitario",
      proveedorDestinoId: null, cuenta: "624", acreedorId: null, enCoste: true,
    }));
  });

  it("el coste de terceros tiene su acreedor; lo incluido en el precio, ni cuenta ni acreedor", async () => {
    abrir("/conceptos-compra/d2?pestana=a-quien");
    expect(await screen.findByText("Hortofrutícola SL")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("tab", { name: "Acreedor" }));
    expect(screen.queryByLabelText("Cuenta contable")).not.toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole("combobox", { name: "Acreedor" })).toHaveValue("pr9"));
    fireEvent.click(screen.getByRole("tab", { name: "Datos" }));
    expect(screen.getByText(/No figura en el pedido/)).toBeInTheDocument();
    escribir("Destino", "EnElPrecio");
    expect(screen.queryByRole("tab", { name: "Acreedor" })).not.toBeInTheDocument();
    pulsar("Guardar");
    await waitFor(() => expect(mandado(put)).toEqual(["/parametros/conceptos-compra/d2", expect.objectContaining({ destino: "EnElPrecio", ambito: "Proveedor", proveedorDestinoId: "pr4", acreedorId: null, enCoste: false })]));
  });
});
