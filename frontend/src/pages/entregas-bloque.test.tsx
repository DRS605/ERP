// V1b3 en React: entregar de una vez los pedidos pendientes repartiendo lo que hay en el almacén.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del: vi.fn(), archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { cuerpoEntregas, filtrosEntregas, primeraEntrega, vaEnParte, type EntregaPropuesta, type PropuestaEntregas } from "../lib/entregasBloque";
import { hoyIso } from "../lib/hoy";
import { EntregasEnBloque } from "./EntregasEnBloque";
import { PedidosVenta } from "./PedidosVenta";

const entrega = (n: number, mas: Partial<EntregaPropuesta> = {}): EntregaPropuesta => ({
  clave: `k${n}`, clienteId: `c${n}`, clienteNombre: `Cliente ${n}`, destino: null, almacen: "Central", transportista: null,
  pedidos: [{ id: `p${n}`, numeroCompleto: `PV2026/00000${n}`, fecha: "2026-11-05", fechaEntrega: null, entera: true }],
  lineas: [{ pedidoId: `p${n}`, lineaPedidoId: `l${n}`, productoId: "x", codigo: "NAR", descripcion: "Naranja", unidad: "kg", pendiente: 60, hay: 60, cantidad: 60, base: 120 }],
  base: 120, kilos: 90, sinPeso: false, avisos: [], peticion: { clienteId: `c${n}`, lineas: [n] }, ...mas,
});
const PROPUESTA: PropuestaEntregas = {
  fecha: "2026-12-23", masTarde: 2, sinPreparar: 0,
  entregas: [
    entrega(1, {
      destino: "Calle Mayor 1", transportista: "Transportes Sur", avisos: ["Cobrar al entregar."], base: 80, kilos: 60, sinPeso: true,
      pedidos: [{ id: "p1", numeroCompleto: "PV2026/000001", fecha: "2026-11-05", fechaEntrega: "2026-11-09", entera: false }],
      lineas: [
        { pedidoId: "p1", lineaPedidoId: "l1", productoId: "x", codigo: "NAR", descripcion: "Naranja", unidad: "kg", pendiente: 60, hay: 40, cantidad: 40, base: 80 },
        { pedidoId: "p1", lineaPedidoId: "l1b", productoId: null, codigo: null, descripcion: "Portes", unidad: null, pendiente: 1, hay: null, cantidad: 1, base: 0 },
      ],
    }),
    entrega(2), entrega(3),
  ],
  fuera: [{ id: "p9", numeroCompleto: "PV2026/000009", fecha: "2026-11-20", fechaEntrega: "2026-12-01", clienteNombre: "Bar Sol", motivo: "No queda nada de «Naranja».", elegido: false }],
};
const MAESTROS: Record<string, unknown> = {
  "/zonas-reparto": [{ id: "z1", codigo: "N", nombre: "Norte", activa: true }], "/transportistas": [{ id: "t1", nombre: "Transportes Sur", activo: true }], "/comerciales": [{ id: "co1", nombre: "Ana", activo: true }],
  "/tipos-tercero": [{ id: "tt1", nombre: "Mayorista", ambito: "Cliente", activo: true }],
  "/inventario/almacenes": [{ id: "a1", codigo: "CEN", nombre: "Central", activo: true }, { id: "a2", codigo: "NOR", nombre: "Norte", activo: true }],
};
const hecho = (n: number) => ({ albaranId: `a${n}`, numeroCompleto: `ALB2026/00000${n}`, base: 100, error: null, codigoError: null });
let propuesta = PROPUESTA;
let hacer: (tanda: { lineas: number[] }[]) => Promise<unknown>;

function montar(ruta = "/entregas-bloque") {
  const router = createMemoryRouter([{ path: "/entregas-bloque", element: <EntregasEnBloque /> }, { path: "/pedidos-venta/:id?", element: <PedidosVenta /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const boton = (nombre: string | RegExp) => screen.getByRole("button", { name: nombre });
const pedidas = () => post.mock.calls.filter((c) => c[0] === "/albaranes-venta/entregas/propuesta").map((c) => c[1] as Record<string, unknown>);
const hechas = () => post.mock.calls.filter((c) => c[0] === "/albaranes-venta/entregas").map((c) => c[1] as { lineas: number[] }[]);
/** Espera a que se vuelva a repartir con lo que se acaba de poner. */
const repartido = (datos: object) => waitFor(() => expect(pedidas().slice(-1)[0]).toMatchObject(datos));
/** Hace los marcados, con su confirmación. */
const hacerMarcados = async (n: string) => {
  await waitFor(() => expect(boton(`Hacer ${n}`)).toBeEnabled());
  fireEvent.click(boton(`Hacer ${n}`));
  fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: `Hacer ${n}` }));
};
const libre = () => waitFor(() => expect(screen.queryByText("Repartiendo lo que hay…")).toBeNull());

describe("Entregar pedidos en bloque", () => {
  beforeEach(() => {
    [get, post, put, archivo].forEach((f) => f.mockReset());
    propuesta = PROPUESTA;
    hacer = (tanda) => Promise.resolve(tanda.map((t) => hecho(t.lineas[0])));
    get.mockImplementation((r: string) => Promise.resolve(MAESTROS[r.split("?")[0]] ?? []));
    post.mockImplementation((r: string, d: never) => (r === "/albaranes-venta/entregas/propuesta" ? Promise.resolve(propuesta) : r === "/albaranes-venta/entregas" ? hacer(d) : Promise.resolve({})));
  });

  it("enseña los albaranes que saldrían, lo que falta de cada pedido y los que no se entregan", async () => {
    montar();
    const tabla = await screen.findByRole("table", { name: "Albaranes que saldrán" });
    expect(pedidas()[0]).toEqual({ fecha: hoyIso(), hasta: null, clienteId: null, tipoCliente: null, zonaId: null, comercialId: null, almacenId: null, transportistaId: null, entregar: "LoQueHay", juntar: false, pedidosFuera: null, cantidades: null });
    const primera = within(tabla).getAllByRole("row")[1];
    ["Cliente 1", "Calle Mayor 1", "Cobrar al entregar.", "09/11/2026", "En parte", "Central", "Transportes Sur", "60", "Y algo sin peso"].forEach((t) => expect(within(primera).getByText(t)).toBeInTheDocument());
    expect(screen.getByText("3 de 3 albaranes").parentElement?.textContent?.replace(/\s/g, " ")).toBe("3 de 3 albaranes · 320,00 € · 240 kg");
    expect(screen.getByText(/^Hay otros 2 pedidos para después/)).toBeInTheDocument();
    const fuera = screen.getByRole("region", { name: "Pedidos que no se entregan" });
    expect(within(fuera).getByText("No queda nada de «Naranja».")).toBeInTheDocument();
    expect(within(fuera).queryByRole("button", { name: "Volver a incluir" })).toBeNull();

    fireEvent.click(within(primera).getByRole("button", { name: "Pedido PV2026/000001" }));
    const detalle = screen.getByRole("table", { name: "Lo que se entrega del PV2026/000001" });
    expect(within(detalle).getAllByRole("row").slice(1).map((f) => within(f).getAllByRole("cell").map((c) => c.textContent?.replace(/\s/g, " ")))).toEqual([
      ["NaranjaNAR", "60 kg", "40", "", "80,00 €"], ["Portes", "1", "", "", "0,00 €"],
    ]);
  });

  it("al cambiar una cantidad o dejar fuera un pedido, vuelve a repartir lo que hay", async () => {
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Pedido PV2026/000001" }));
    const cuanto = () => screen.getByRole("spinbutton", { name: "Cuánto se entrega de Naranja" });
    fireEvent.change(cuanto(), { target: { value: "" } });
    fireEvent.blur(cuanto());
    expect(cuanto()).toHaveValue(40);
    fireEvent.change(cuanto(), { target: { value: "25" } });
    expect(pedidas()).toHaveLength(1);
    fireEvent.blur(cuanto());
    await repartido({ cantidades: [{ lineaPedidoId: "l1", cantidad: 25 }], pedidosFuera: null });
    await libre();

    propuesta = { ...PROPUESTA, entregas: [entrega(2), entrega(3)], fuera: [{ ...PROPUESTA.fuera[0], id: "p1", numeroCompleto: "PV2026/000001", motivo: "Lo has dejado fuera.", elegido: true }] };
    fireEvent.click(boton("Dejar fuera PV2026/000001"));
    await repartido({ pedidosFuera: ["p1"] });
    fireEvent.click(await screen.findByRole("button", { name: "Volver a incluir" }));
    await repartido({ pedidosFuera: null, cantidades: null });
  });

  it("lo de los albaranes sin marcar se puede repartir entre los demás", async () => {
    montar();
    fireEvent.click(await screen.findByRole("checkbox", { name: "Hacer el de PV2026/000002" }));
    expect(boton("Hacer 2 albaranes")).toBeEnabled();
    expect(screen.getByText(/La mercancía del que no está marcado sigue contando para él/)).toBeInTheDocument();
    fireEvent.click(boton("Repartirla entre los demás"));
    await repartido({ pedidosFuera: ["p2"] });
    await libre();
    fireEvent.click(screen.getByRole("checkbox", { name: "Hacer todos" }));
    expect(boton("Hacer los albaranes")).toBeDisabled();
  });

  it("pide lo que se elige arriba", async () => {
    montar();
    await screen.findByRole("table", { name: "Albaranes que saldrán" });
    fireEvent.change(screen.getByLabelText("Fecha de los albaranes"), { target: { value: "2026-12-24" } });
    expect(screen.getByLabelText("Pedidos para entregar hasta")).toHaveValue("2026-12-24");
    fireEvent.change(screen.getByLabelText("Pedidos para entregar hasta"), { target: { value: "2026-12-26" } });
    fireEvent.change(screen.getByLabelText("Se entrega"), { target: { value: "SoloCompletos" } });
    fireEvent.change(screen.getByLabelText("A quien le da igual"), { target: { value: "si" } });
    fireEvent.change(await screen.findByLabelText("Sale del almacén"), { target: { value: "a2" } });
    fireEvent.click(boton("Más opciones"));
    fireEvent.change(screen.getByLabelText("Zona de reparto"), { target: { value: "z1" } });
    fireEvent.change(screen.getByLabelText("Transportista"), { target: { value: "t1" } });
    fireEvent.change(screen.getByLabelText("Comercial"), { target: { value: "co1" } });
    fireEvent.change(screen.getByLabelText("Tipo de cliente"), { target: { value: "Mayorista" } });
    await repartido({ fecha: "2026-12-24", hasta: "2026-12-26", entregar: "SoloCompletos", juntar: true, almacenId: "a2", zonaId: "z1", transportistaId: "t1", comercialId: "co1", tipoCliente: "Mayorista" });
    fireEvent.click(boton("Menos opciones"));
    expect(boton("Más opciones (4)")).toBeInTheDocument();
  });

  it("avisa antes de dejar el almacén en negativo", async () => {
    propuesta = { ...PROPUESTA, entregas: [entrega(1, { lineas: [{ ...PROPUESTA.entregas[0].lineas[0], cantidad: 60 }] })] };
    montar();
    await screen.findByRole("table", { name: "Albaranes que saldrán" });
    fireEvent.change(screen.getByLabelText("Se entrega"), { target: { value: "Todo" } });
    await repartido({ entregar: "Todo" });
    await libre();
    fireEvent.click(boton("Hacer 1 albarán"));
    expect(within(screen.getByRole("alertdialog")).getByText("Se entrega más de lo que hay: el almacén quedará en negativo.")).toBeInTheDocument();
  });

  it("hace los marcados, dice los que no se han hecho y luego los imprime y los envía juntos", async () => {
    hacer = (tanda) => Promise.resolve(tanda.map((t) => (t.lineas[0] === 2 ? { albaranId: null, numeroCompleto: null, base: null, error: "De «Naranja» hay 3 para esta entrega y lleva 60.", codigoError: "albaranventa.no_hay_bastante" } : hecho(t.lineas[0]))));
    archivo.mockResolvedValue(new Blob());
    montar();
    await hacerMarcados("3 albaranes");
    expect(await screen.findByRole("heading", { name: "2 albaranes hechos" })).toBeInTheDocument();
    expect(hechas()).toEqual([[{ clienteId: "c1", lineas: [1] }, { clienteId: "c2", lineas: [2] }, { clienteId: "c3", lineas: [3] }]]);
    expect(within(screen.getByRole("region", { name: "Los que no se han hecho" })).getByText("De «Naranja» hay 3 para esta entrega y lleva 60.")).toBeInTheDocument();
    expect(boton("ALB2026/000003")).toBeInTheDocument();

    fireEvent.click(boton("Imprimir juntos"));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/albaranes-venta/impresion", { ids: ["a1", "a3"] }));
    fireEvent.click(boton("Enviar por correo"));
    expect(screen.getByRole("alertdialog", { name: "Enviar 2 albaranes por correo" })).toBeInTheDocument();
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Enviar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/albaranes-venta/a3/enviar", {}));
    expect(await screen.findByText("2 albaranes enviados.")).toBeInTheDocument();

    fireEvent.click(boton("Preparar los que falten"));
    expect(await screen.findByRole("table", { name: "Albaranes que saldrán" })).toBeInTheDocument();
  });

  it("de lo entregado sale una carta de porte por transportista", async () => {
    const router = montar();
    await hacerMarcados("3 albaranes");
    await screen.findByRole("heading", { name: "3 albaranes hechos" });
    expect(boton("Carta de porte de Transportes Sur (1)")).toBeInTheDocument();
    fireEvent.click(boton("Carta de porte de lo que va sin transportista (2)"));
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/cartas-porte/nuevo?albaran=a2&albaran=a3"));
  });

  it("si se para o se corta, dice lo que queda sin hacer", async () => {
    propuesta = { ...PROPUESTA, entregas: Array.from({ length: 7 }, (_, i) => entrega(i + 1)) };
    let seguir: (v: unknown) => void = () => undefined;
    hacer = () => new Promise((r) => { seguir = r; });
    montar();
    await hacerMarcados("7 albaranes");
    fireEvent.click(await screen.findByRole("button", { name: "Parar" }));
    seguir([1, 2, 3, 4, 5].map(hecho));
    expect(await screen.findByText("Has parado antes de terminar: quedan 2 sin hacer.")).toBeInTheDocument();

    hacer = () => Promise.reject(new Error("No hay conexión."));
    fireEvent.click(boton("Preparar los que falten"));
    await hacerMarcados("7 albaranes");
    expect((await screen.findByRole("alert")).textContent).toBe("Se ha cortado: No hay conexión. Puede que alguno de los últimos sí se haya hecho. Al preparar los que faltan no se repite ninguno.");
  });

  it("dice por qué no sale ninguno", async () => {
    propuesta = { fecha: "2026-12-23", entregas: [], fuera: PROPUESTA.fuera, masTarde: 1, sinPreparar: 0 };
    montar();
    expect(await screen.findByText("De los pedidos que tocan no se puede entregar ninguno.")).toBeInTheDocument();
    expect(await screen.findByText(/^Hay otro pedido para después/)).toBeInTheDocument();
    expect(boton("Hacer los albaranes")).toBeDisabled();
  });
});

describe("Fecha de entrega del pedido", () => {
  const pedido = (n: number, mas: object = {}) => ({ id: `p${n}`, estado: "Confirmado", numeroCompleto: `PV2026/00000${n}`, clienteId: "c1", clienteNombre: `Cliente ${n}`, fecha: "2026-12-02", fechaEntrega: null, facturaId: null, total: 242, servidoCompleto: false,
    lineas: [{ id: `l${n}`, descripcion: "Naranja", cantidad: 10, precioUnitario: 1, codigoIva: "IVA4", base: 10, cantidadServida: 0, cantidadFacturada: 0, pendienteServir: 10 }], ...mas });
  const pedidos = [pedido(1, { fechaEntrega: "2026-12-05" }), pedido(2, { estado: "Facturado", fechaEntrega: "2026-12-05" }), pedido(3)];
  beforeEach(() => {
    [get, post, put].forEach((f) => f.mockReset());
    get.mockImplementation((r: string) => Promise.resolve(r === "/pedidos-venta" ? pedidos : pedidos.find((p) => r === `/pedidos-venta/${p.id}`) ?? []));
  });

  it("la lista la enseña, en rojo si ya ha pasado y falta algo, y lleva a entregar en bloque", async () => {
    const router = montar("/pedidos-venta");
    const dia = (n: string) => within(screen.getByText(n).closest("tr")!).getByText("05/12/2026");
    await screen.findByText("PV2026/000001");
    expect(dia("PV2026/000001")).toHaveClass("mal");
    expect(dia("PV2026/000002")).not.toHaveClass("mal");
    fireEvent.click(boton("Entregar en bloque"));
    await waitFor(() => expect(router.state.location.pathname).toBe("/entregas-bloque"));
  });

  it("se cambia mientras quede algo por entregar; si no se puede guardar, vuelve la de antes", async () => {
    montar("/pedidos-venta/p1");
    const campo = await screen.findByLabelText("Fecha de entrega");
    fireEvent.blur(campo);
    expect(put).not.toHaveBeenCalled();
    put.mockRejectedValueOnce(new Error("El pedido es del 02/12/2026."));
    fireEvent.change(campo, { target: { value: "2026-12-01" } });
    fireEvent.blur(campo);
    expect(await screen.findByText("El pedido es del 02/12/2026.")).toBeInTheDocument();
    expect(campo).toHaveValue("2026-12-05");
    put.mockResolvedValue(pedido(1, { fechaEntrega: "2026-12-28" }));
    fireEvent.change(campo, { target: { value: "2026-12-28" } });
    fireEvent.blur(campo);
    expect(await screen.findByText("Para entregar el 28/12/2026.")).toBeInTheDocument();
    expect(put).toHaveBeenLastCalledWith("/pedidos-venta/p1/fecha-entrega", { fecha: "2026-12-28" });
  });

  it("de un pedido ya facturado solo se lee", async () => {
    montar("/pedidos-venta/p2");
    expect(await screen.findByText("Para entregar el 05/12/2026")).toBeInTheDocument();
    expect(screen.queryByLabelText("Fecha de entrega")).toBeNull();
  });

  it("se pone al hacer el pedido", async () => {
    montar("/pedidos-venta/nuevo");
    expect(await screen.findByLabelText("Fecha de entrega")).toHaveAttribute("min", hoyIso());
  });
});

describe("Lo que se pide y lo que se dice", () => {
  it("solo se envían las cantidades y los pedidos que se han tocado", () => {
    const f = { ...filtrosEntregas(), fecha: "2026-12-23" };
    expect(cuerpoEntregas(f, [], {})).toMatchObject({ fecha: "2026-12-23", juntar: false, pedidosFuera: null, cantidades: null });
    expect(cuerpoEntregas(f, ["p1"], { l1: { pedidoId: "p1", cantidad: 0 } })).toMatchObject({ pedidosFuera: ["p1"], cantidades: [{ lineaPedidoId: "l1", cantidad: 0 }] });
  });
  it("de varios pedidos vale el día más próximo, y va en parte si alguno no va entero", () => {
    const p = PROPUESTA.entregas[1].pedidos[0];
    const e = entrega(1, { pedidos: [p, { ...p, fechaEntrega: "2026-12-28" }, { ...p, fechaEntrega: "2026-12-24", entera: false }] });
    expect(primeraEntrega(e)).toBe("2026-12-24");
    expect(primeraEntrega(entrega(1))).toBeNull();
    expect([vaEnParte(e), vaEnParte(entrega(1))]).toEqual([true, false]);
  });
});
