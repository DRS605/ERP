import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), permisos: { sin: [] as string[] } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del }, urlApi: (r: string) => r }));
vi.mock("../lib/sesion", () => ({ sesion: { token: "t", empresa: { id: "e1", nombre: "Mi empresa" }, tienePermiso: (p: string) => !permisos.sin.includes(p) } }));

import { CampoSerie } from "../components/SelectorSerie";
import { ambitosDe, hayQueElegirSerie, numeroDeSerie, textoSerie, type EjercicioDeSerie, type FichaDeSerie, type Serie } from "../lib/series";
import { Series } from "./Series";

const serie = (mas: Partial<Serie> = {}): Serie => ({
  id: "s1", tipoDocumento: "Factura", ejercicio: 2026, prefijo: "FA", siguienteNumero: 13, nombre: "Facturas", siguiente: "FA2026/000013", reiniciaCadaAnio: true, seElige: true, activa: true, general: true,
  inicios: [], documentos: 12, ultimaFecha: "2026-12-20", faltan: 0, numerada: true, asignaciones: 0, ...mas,
});
const EXPORTACION = serie({ id: "s2", prefijo: "EXP", nombre: "Exportación", siguienteNumero: 1, siguiente: "EXP2026/000001", general: false, documentos: 0, ultimaFecha: null, numerada: false, asignaciones: 1 });
const ANTIGUA = serie({ id: "s3", prefijo: "FV", nombre: "Las de antes", general: false, activa: false, faltan: 2 });
const PEDIDOS = serie({ id: "s4", tipoDocumento: "PedidoCompra", prefijo: "PC", nombre: "Pedidos de compra", siguiente: "PC2026/00004", documentos: 3 });
const ANIOS: EjercicioDeSerie[] = [
  {
    ejercicio: 2026, primerNumero: null, primero: "FA2026/000001", ultimo: "FA2026/000012", documentos: 9, primeraFecha: "2026-01-04", ultimaFecha: "2026-12-20", faltan: 3,
    huecos: [{ desde: "FA2026/000004", hasta: "FA2026/000005", cuantos: 2 }, { desde: "FA2026/000008", hasta: "FA2026/000008", cuantos: 1 }], repetidos: [],
    desordenados: [{ numero: "FA2026/000010", fecha: "2026-11-02", anterior: "FA2026/000009", fechaAnterior: "2026-11-05" }], totalDesordenados: 4,
  },
  { ejercicio: 2025, primerNumero: 100, primero: "FA2025/000100", ultimo: "FA2025/000130", documentos: 31, primeraFecha: "2025-02-01", ultimaFecha: "2025-12-30", faltan: 0, huecos: [], repetidos: [], desordenados: [], totalDesordenados: 0 },
];

let datos: Record<string, unknown>;
const ficha = (s: Serie, mas: Partial<FichaDeSerie> = {}): FichaDeSerie => ({ serie: s, asignadas: [], usos: [], ...mas });
beforeEach(() => {
  permisos.sin = [];
  [get, post, put, del].forEach((f) => f.mockReset());
  datos = {
    "/series": [serie(), EXPORTACION, ANTIGUA, PEDIDOS], "/series/s1": ficha(serie()), "/series/s3": ficha(ANTIGUA), "/series/s4": ficha(PEDIDOS), "/series/s1/numeracion": ANIOS, "/series/s2/numeracion": [],
    "/series/s2": ficha(EXPORTACION, { asignadas: [{ id: "as1", tipoDocumento: "Factura", ambito: "Cliente", terceroId: "c1", prefijo: "EXP", nombre: "Bar Sol" }], usos: [{ que: "Caja", nombre: "Feria" }] }),
    "/series/activas": [{ tipoDocumento: "Factura", prefijo: "FA", nombre: "Facturas" }, { tipoDocumento: "Factura", prefijo: "EXP", nombre: "Exportación" }, { tipoDocumento: "PedidoCompra", prefijo: "PC", nombre: "Pedidos de compra" }],
    "/clientes/buscar": { elementos: [{ id: "c2", codigo: "7", nombre: "Frutas Pérez" }] }, "/centros-coste": [{ id: "cc1", codigo: "N", nombre: "Norte", activo: true }],
  };
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  put.mockImplementation((r: string, c: object) => Promise.resolve({ ...serie(), ...c, id: r.split("/")[2] }));
  post.mockResolvedValue(EXPORTACION);
  del.mockResolvedValue(undefined);
});
function montar(ruta: string) {
  const router = createMemoryRouter([{ path: "/series/:id?", element: <Series /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const boton = (name: string | RegExp) => screen.getByRole("button", { name });
const pulsar = (name: string | RegExp) => fireEvent.click(boton(name));
const pestana = (name: string) => fireEvent.click(screen.getByRole("tab", { name }));
const escribir = (etiqueta: string | RegExp, value: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value } });

describe("Series y numeración", () => {
  it("la lista dice por cuál va cada una, de quién es y si le falta algún número; las de baja, si se piden", async () => {
    montar("/series");
    const general = (await screen.findByText("FA2026/000013")).closest("tr")!;
    expect(general).toHaveTextContent("Facturas");
    expect(general).toHaveTextContent("General");
    expect(general).toHaveTextContent("20/12/2026");
    expect(screen.getByText("EXP2026/000001").closest("tr")).toHaveTextContent("1 asignada");
    expect(screen.queryByText("Las de antes")).toBeNull();
    pulsar(/Incluir las de baja/);
    expect(screen.getByText("Las de antes").closest("tr")).toHaveTextContent("De baja");
  });

  it("una nueva enseña cómo será su primer número y se guarda con él", async () => {
    montar("/series/nuevo");
    await screen.findByLabelText(/^Prefijo/);
    escribir(/^Prefijo/, "ne");
    escribir("Nombre", "Tienda norte");
    escribir(/^Primer número de/, "250");
    const anio = new Date().getFullYear();
    expect(screen.getByRole("note")).toHaveTextContent(`El próximo será el NE${anio}/000250.`);
    escribir(/^Qué numera/, "PedidoCompra");
    expect(screen.getByRole("note")).toHaveTextContent(`NE${anio}/00250.`);
    pulsar("Guardar");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/series", {
      tipoDocumento: "PedidoCompra", prefijo: "NE", nombre: "Tienda norte", reiniciaCadaAnio: true, seElige: true, general: false, inicios: [{ ejercicio: anio, primerNumero: 250 }],
    }));
  });

  it("la que ya ha numerado no cambia de prefijo, y su general no se quita sin poner otra", async () => {
    montar("/series/s1");
    expect(await screen.findByLabelText(/^Prefijo/)).toBeDisabled();
    expect(screen.getByLabelText(/^Es la general/)).toBeDisabled();
    expect(screen.queryByRole("button", { name: "Dar de baja" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Eliminar" })).toBeNull();
    fireEvent.click(screen.getByLabelText("Empieza de nuevo cada año"));
    pulsar("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalledWith("/series/s1", expect.objectContaining({ prefijo: "FA", reiniciaCadaAnio: false, inicios: [] })));
  });

  it("lo que no se puede guardar se dice en la ficha", async () => {
    put.mockRejectedValue(new Error("El primer número no puede pasar del que ya se ha usado."));
    montar("/series/s2");
    fireEvent.change(await screen.findByLabelText("Primer número de 2026"), { target: { value: "0" } });
    pulsar("Guardar");
    expect(await screen.findByText("El primer número es un entero mayor que cero.")).toBeInTheDocument();
    expect(put).not.toHaveBeenCalled();
    escribir("Primer número de 2026", "8");
    pulsar("Guardar");
    expect(await screen.findByText("El primer número no puede pasar del que ya se ha usado.")).toBeInTheDocument();
  });

  it("repasa sus números año por año: lo que falta y lo que lleva una fecha desordenada", async () => {
    montar("/series/s1");
    await screen.findByLabelText(/^Prefijo/);
    pestana("Numeración");
    const tabla = await screen.findByRole("table", { name: "Números de cada año" });
    expect(within(tabla).getByText("2025").closest("tr")).toHaveTextContent("Ninguno");
    const de2026 = screen.getByRole("region", { name: "Lo que hay que mirar de 2026" });
    expect(within(de2026).getByText("FA2026/000004 a FA2026/000005")).toBeInTheDocument();
    expect(within(de2026).getByText("FA2026/000008")).toBeInTheDocument();
    expect(within(de2026).getByRole("table", { name: "Fechas desordenadas de 2026" })).toHaveTextContent("FA2026/00001002/11/2026FA2026/00000905/11/2026");
    expect(within(de2026).getByText("Y otros 3.")).toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "Lo que hay que mirar de 2025" })).toBeNull();
  });

  it("si los que faltan son los del principio, se dice por cuál empezó ese año", async () => {
    datos["/series/s1/numeracion"] = [{ ...ANIOS[1], primerNumero: null, faltan: 99, huecos: [{ desde: "FA2025/000001", hasta: "FA2025/000099", cuantos: 99 }] }];
    montar("/series/s1?pestana=numeracion");
    fireEvent.click(await screen.findByRole("button", { name: "En 2025 se empezó por el FA2025/000100" }));
    datos["/series/s1/numeracion"] = [ANIOS[1]];
    await waitFor(() => expect(put).toHaveBeenCalledWith("/series/s1", { inicios: [{ ejercicio: 2025, primerNumero: 100 }] }));
    await waitFor(() => expect(screen.queryByRole("region", { name: "Lo que hay que mirar de 2025" })).toBeNull());
  });

  it("dice quién la usa, se le pone a un cliente o a un centro y se le quita", async () => {
    const router = montar("/series/s2");
    await screen.findByLabelText(/^Prefijo/);
    pestana("Quién la usa");
    const quienes = await screen.findByRole("table", { name: "Quién la tiene" });
    expect(quienes).toHaveTextContent("ClienteBar Sol");
    expect(screen.getByRole("table", { name: "Dónde está puesta" })).toHaveTextContent("CajaFeria");
    fireEvent.change(document.getElementById("se_quien")!, { target: { value: "pe" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Frutas Pérez/ }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/series/asignaciones", { tipoDocumento: "Factura", ambito: "Cliente", terceroId: "c2", prefijo: "EXP" }));
    escribir("A un", "Centro");
    fireEvent.change(document.getElementById("se_quien")!, { target: { value: "cc1" } });
    await waitFor(() => expect(put).toHaveBeenCalledWith("/series/asignaciones", { tipoDocumento: "Factura", ambito: "Centro", terceroId: "cc1", prefijo: "EXP" }));
    pulsar("Quitar a Bar Sol");
    await waitFor(() => expect(del).toHaveBeenCalledWith("/series/asignaciones/as1"));
    fireEvent.click(within(quienes).getByRole("button", { name: "Bar Sol" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/clientes/c1"));
  });

  it("los pasa a otra serie de los mismos documentos", async () => {
    post.mockResolvedValue({ cuantos: 1 });
    montar("/series/s2?pestana=quien");
    fireEvent.click(await screen.findByRole("button", { name: "Pasarlos a otra serie" }));
    const dialogo = screen.getByRole("dialog");
    await within(dialogo).findByRole("option", { name: "FA · Facturas" });
    expect(within(dialogo).getAllByRole("option").map((o) => o.textContent)).toEqual(["Elige una serie", "FA · Facturas"]);
    fireEvent.change(within(dialogo).getByLabelText("Serie"), { target: { value: "FA" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Pasarlos" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/series/s2/pasar", { serieId: "s1" }));
  });

  it("se da de baja, se reactiva y, si no ha numerado nada, se elimina", async () => {
    montar("/series/s2");
    await screen.findByLabelText(/^Prefijo/);
    pulsar("Dar de baja");
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Dar de baja" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/series/s2", { activa: false }));
    fireEvent.click(await screen.findByRole("button", { name: "Reactivar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/series/s2", { activa: true }));
  });

  it("sin permiso de ajustes se mira y no se toca", async () => {
    permisos.sin = ["empresa.ajustes"];
    montar("/series/s2");
    await screen.findByLabelText(/^Prefijo/);
    expect(screen.queryByRole("button", { name: "Guardar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Dar de baja" })).toBeNull();
    pestana("Quién la usa");
    await screen.findByRole("table", { name: "Quién la tiene" });
    expect(screen.queryByRole("button", { name: /Quitar/ })).toBeNull();
    expect(screen.queryByText("Ponérsela a otro")).toBeNull();
  });
});

describe("Elegir la serie de un documento", () => {
  const FA = { prefijo: "FA", nombre: "Facturas" };
  const EXP = { prefijo: "EXP", nombre: "Exportación" };
  const opciones = () => within(screen.getByLabelText("Serie")).getAllByRole("option").map((o) => o.textContent);

  it("solo se pregunta si hay otra además de la suya, que va la primera y ya puesta", () => {
    const { rerender, container } = render(<CampoSerie id="x" elegibles={{ suya: "FA", series: [FA] }} valor="" onCambio={() => undefined} />);
    expect(container).toBeEmptyDOMElement();
    const elegir = vi.fn();
    rerender(<CampoSerie id="x" elegibles={{ suya: "EXP", series: [FA, EXP] }} valor="" onCambio={elegir} />);
    expect(opciones()).toEqual(["EXP · Exportación", "FA · Facturas"]);
    fireEvent.change(screen.getByLabelText("Serie"), { target: { value: "FA" } });
    expect(elegir).toHaveBeenCalledWith("FA");
    // La que ya no se usa y está puesta no desaparece.
    rerender(<CampoSerie id="x" elegibles={{ suya: "FA", series: [FA] }} valor="VIEJA" onCambio={elegir} />);
    expect(opciones()).toEqual(["FA · Facturas", "VIEJA"]);
  });

  it("para varios clientes a la vez, la de cada uno o la misma para todos", () => {
    render(<CampoSerie id="x" elegibles={{ suya: "FA", series: [FA, EXP] }} deVarios="La de cada cliente" valor="FA" onCambio={() => undefined} />);
    expect(opciones()).toEqual(["La de cada cliente", "FA · Facturas", "EXP · Exportación"]);
    expect(screen.getByLabelText("Serie")).toHaveValue("FA");
  });

  it("los números se leen como en el documento", () => {
    expect(numeroDeSerie("Factura", "FA", 2026, 12)).toBe("FA2026/000012");
    expect(numeroDeSerie("AlbaranVenta", "AV", 2026, 12)).toBe("AV2026/00012");
    expect(numeroDeSerie("PedidoVenta", "", 2026, 12)).toBe("12");
    expect(numeroDeSerie("CartaPorte", "", 2026, 12)).toBe("2026/00012");
    expect(textoSerie({ prefijo: "", nombre: "Pedidos de venta" })).toBe("Sin prefijo · Pedidos de venta");
    expect(hayQueElegirSerie({ suya: "PV", series: [{ prefijo: "PV", nombre: "" }, { prefijo: "", nombre: "" }] })).toBe(false);
    expect(ambitosDe("PedidoCompra")).toEqual(["Proveedor", "Centro"]);
    expect(ambitosDe("CartaPorte")).toEqual([]);
  });
});
