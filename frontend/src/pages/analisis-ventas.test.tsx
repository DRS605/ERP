// «Análisis de ventas»: la lista de informes, un informe abierto con sus cifras, gráfico y tabla, y lo que se le cambia.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";
import type { Consulta, Diseno } from "../lib/analisis";

const { get, post, put, del, descargar, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), descargar: vi.fn(), permisos: { quitados: [] as string[] } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del }, ApiError: class extends Error {} }));
vi.mock("../lib/listadoTerceros", () => ({ descargarListado: descargar }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.quitados.includes(p), token: "t", usuario: null, empresa: null } }));

import { AnalisisVentas } from "./AnalisisVentas";

const CLIENTE = "0190f3a2-1b2c-7d3e-8f40-123456789abc";
const dimensiones = [
  { clave: "cliente", nombre: "Cliente", grupo: "Cliente", esFecha: false, conCodigo: true, conTexto: true },
  { clave: "comercial", nombre: "Comercial", grupo: "Cliente", esFecha: false, conCodigo: true, conTexto: true },
  { clave: "mes", nombre: "Mes", grupo: "Fecha", esFecha: true, conCodigo: false, conTexto: false },
];
const medidas = [
  { clave: "base", nombre: "Base imponible", grupo: "Importes", formato: "Importe", aditiva: true },
  { clave: "margen", nombre: "Margen", grupo: "Resultado", formato: "Importe", aditiva: true },
];
const CATALOGO = {
  datos: [
    { clave: "ventas", nombre: "Ventas", area: "ventas", fechas: [{ clave: "factura", nombre: "Fecha de factura", prevista: false }, { clave: "operacion", nombre: "Fecha de operación", prevista: false }], dimensiones, medidas },
    { clave: "pedidos", nombre: "Pedidos", area: "ventas", fechas: [{ clave: "pedido", nombre: "Fecha de pedido", prevista: false }], dimensiones: dimensiones.slice(0, 1), medidas: medidas.slice(0, 1) },
  ],
  informes: [
    { clave: "ventas-cliente", nombre: "Ventas por cliente", periodo: "anio", consulta: { datos: "ventas", filas: ["cliente"], medidas: ["base", "margen"], comparar: "AnioAnterior", participacion: true } },
    { clave: "ventas-comercial", nombre: "Ventas por comercial", periodo: "anio", consulta: { datos: "ventas", filas: ["comercial", "cliente"], medidas: ["base"] } },
    { clave: "pedidos-cliente", nombre: "Pedidos por cliente", periodo: "anio", consulta: { datos: "pedidos", filas: ["cliente"], medidas: ["base"] } },
  ],
};
const v = (nombre: string, clave: string | null = nombre, codigo: string | null = null) => ({ clave, codigo, nombre });
const f = (nivel: number, valor: object, valores: number[], anteriores: number[] | null) => ({ nivel, valor, medidas: valores, anteriores, celdas: null, participacion: 50, acumulado: null, clase: null, esResto: false });
/** Lo que contesta el servidor a una consulta: dos clientes con sus dos medidas, comparadas si se pide. */
const respuesta = (c: Consulta) => {
  const comparado = c.comparar !== "Ninguna";
  const n = c.medidas.length;
  const fila = (nivel: number, valor: object, a: number[], b: number[]) => f(nivel, valor, a.slice(0, n), comparado ? b.slice(0, n) : null);
  const clientes = (nivel: number) => [fila(nivel, v("Bar La Plaza", CLIENTE, "4"), [1200, 300], [1000, 400]), fila(nivel, v("Cliente de contado"), [300, -20], [0, 0])];
  return {
    datos: c.datos, titulo: "Informe", fecha: { clave: "factura", nombre: "Fecha de factura" }, desde: c.desde, hasta: c.hasta, desdeAnterior: comparado ? "2025-01-01" : null, hastaAnterior: comparado ? "2025-12-24" : null,
    dimensiones: c.filas.map((x) => dimensiones.find((d) => d.clave === x)), medidas: c.medidas.map((x) => medidas.find((m) => m.clave === x)), columna: null, columnas: [],
    filas: [fila(0, v("Total"), [1500, 280], [1000, 400]), ...(c.filas.length > 1 ? [fila(1, v("Ana Sanz", "a"), [1500, 280], [1000, 400]), ...clientes(2)] : c.filas.length ? clientes(1) : [])],
    filtros: c.filtros.map((x) => ({ dimension: x.dimension, nombre: x.dimension, operador: x.operador, valores: x.valores.map((k) => (k === CLIENTE ? v("Bar La Plaza", CLIENTE, "4") : v(k))) })),
    grupos: c.filas.length > 1 ? 1 : 2, incompleto: false,
  };
};
const REGISTROS = {
  documento: "facturas", registros: 1, totales: [null, null, 1200],
  columnas: [{ clave: "documento", nombre: "Factura", formato: "Texto" }, { clave: "fecha", nombre: "Fecha", formato: "Fecha" }, { clave: "base", nombre: "Base imponible", formato: "Importe" }],
  filas: [{ documentoId: "f1", celdas: ["FA2026/000001", "2026-02-03", 1200] }],
};
const guardado = (mas: object = {}) => ({ id: "g1", pantalla: "analisis-ventas", nombre: "Mis ventas", configuracionJson: JSON.stringify({ datos: "ventas", filas: ["comercial"], medidas: ["base"], periodo: "mes" }), compartida: false, predeterminada: false, mia: true, ...mas });

let guardados: object[];
const abrir = async (ruta = "/analisis-ventas", espera: string | RegExp = "Análisis de ventas") => {
  const rutas = createMemoryRouter([{ path: "/analisis-ventas", element: <AnalisisVentas /> }, { path: "/facturas/:id", element: <p>Factura abierta</p> }, { path: "/clientes/:id", element: <p>Cliente abierto</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={rutas} /></ProveedorToast>);
  await screen.findByRole("heading", { level: 1, name: espera });
  return rutas;
};
const consultas = () => post.mock.calls.filter(([r]) => r === "/informes/analisis/consulta").map(([, c]) => c as Consulta);
const ultima = () => consultas()[consultas().length - 1];
const tabla = async () => screen.findByRole("table", { name: "Informe" });
const texto = (e: HTMLElement) => e.textContent!.replace(/\u00a0/g, " ");
const boton = (nombre: string | RegExp, en: HTMLElement = document.body) => within(en).getByRole("button", { name: nombre });
const menuDe = (fila: string, opcion: string) => { fireEvent.click(boton(`Acciones de ${fila}`)); fireEvent.click(screen.getByRole("menuitem", { name: opcion })); };

beforeEach(() => {
  [get, post, put, del, descargar].forEach((x) => x.mockReset());
  permisos.quitados = [];
  guardados = [];
  descargar.mockResolvedValue(undefined);
  put.mockResolvedValue(undefined);
  del.mockResolvedValue(undefined);
  get.mockImplementation((r: string) => Promise.resolve(r.includes("/catalogo") ? CATALOGO : r.includes("/vistas") ? guardados : [{ valor: v("Bar La Plaza", CLIENTE, "4"), registros: 12 }, { valor: v("Hotel Mirador", "c2", "7"), registros: 1234 }]));
  post.mockImplementation((r: string, c: unknown) => Promise.resolve(r.endsWith("/consulta") ? respuesta(c as Consulta) : r.endsWith("/registros") ? REGISTROS : guardado({ id: "g9", nombre: (c as { nombre: string }).nombre })));
});

describe("Lista de informes de análisis", () => {
  it("están por origen de datos, se buscan sin acentos y se abren", async () => {
    const rutas = await abrir();
    expect(get).toHaveBeenCalledWith("/informes/analisis/catalogo?area=ventas");
    expect(within(screen.getByRole("region", { name: "Ventas" })).getAllByRole("listitem")).toHaveLength(2);
    expect(screen.queryByRole("region", { name: "Informes guardados" })).not.toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Buscar informes"), { target: { value: "comércial" } });
    expect(screen.queryByRole("region", { name: "Pedidos" })).not.toBeInTheDocument();
    fireEvent.click(boton("Ventas por comercial"));
    expect(await screen.findByRole("heading", { level: 1, name: "Ventas por comercial" })).toBeInTheDocument();
    expect(rutas.state.location.search).toBe("?informe=ventas-comercial");
    fireEvent.click(boton("Volver a Análisis de ventas"));
    expect(await screen.findByRole("region", { name: "Pedidos" })).toBeInTheDocument();
    expect(rutas.state.location.search).toBe("");
  });

  it("los guardados se renombran y se eliminan; los de otro, solo con permiso", async () => {
    guardados = [guardado(), guardado({ id: "g2", nombre: "Los de todos", compartida: true, mia: false })];
    permisos.quitados = ["empresa.ajustes"];
    await abrir();
    const suyos = screen.getByRole("region", { name: "Informes guardados" });
    expect(within(suyos).getByText("Compartido")).toBeInTheDocument();
    expect(within(suyos).queryByRole("button", { name: "Eliminar Los de todos" })).not.toBeInTheDocument();
    fireEvent.click(boton("Cambiar nombre de Mis ventas"));
    fireEvent.change(screen.getByLabelText("Nombre"), { target: { value: "Ventas del mes" } });
    fireEvent.click(boton("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/informes/vistas/g1", expect.objectContaining({ nombre: "Ventas del mes", configuracion: expect.stringContaining('"periodo":"mes"') as string })));
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    fireEvent.click(boton("Eliminar Mis ventas"));
    fireEvent.click(boton("Eliminar", screen.getByRole("alertdialog")));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/informes/vistas/g1"));
  });

  it("si el catálogo no llega, lo dice", async () => {
    get.mockRejectedValue(new Error("Sin permiso para ver los informes."));
    await abrir();
    expect(await screen.findByRole("alert")).toHaveTextContent("Sin permiso para ver los informes.");
  });
});

describe("Un informe de análisis", () => {
  it("compara cada medida con el año anterior, en las cifras y en la tabla", async () => {
    await abrir("/analisis-ventas?informe=ventas-cliente", "Ventas por cliente");
    const t = await tabla();
    expect(ultima()).toMatchObject({ datos: "ventas", filas: ["cliente"], medidas: ["base", "margen"], comparar: "AnioAnterior", participacion: true });
    expect(texto(boton(/^Base imponible/, document.querySelector<HTMLElement>(".cifras-analisis")!))).toBe("Base imponible1.500,00 €+50,00 %Anterior: 1.000,00 €");
    const filas = within(t).getAllByRole("row");
    expect(texto(filas[2])).toContain("4Bar La Plaza⋯1.200,001.000,00+200,00+20,00 %300,00400,00−100,00−25,00 %");
    expect(texto(filas[filas.length - 1])).toContain("TotalRegistros1.500,001.000,00+500,00+50,00 %");
    within(t).getAllByText("−20,00").forEach((x) => expect(x).toHaveClass("neg"));
    // El gráfico es de la medida elegida en las cifras.
    const grafico = screen.getByRole("region", { name: "Gráfico" });
    expect(texto(grafico)).toContain("Base imponible");
    fireEvent.click(boton(/^Margen/, document.querySelector<HTMLElement>(".cifras-analisis")!));
    expect(texto(screen.getByRole("region", { name: "Gráfico" }))).toContain("Margen");
  });

  it("lo que se cambia se pide de nuevo, queda en la dirección y se puede restablecer", async () => {
    const rutas = await abrir("/analisis-ventas?informe=ventas-cliente", "Ventas por cliente");
    await tabla();
    fireEvent.change(screen.getByLabelText("Comparación"), { target: { value: "Ninguna" } });
    await waitFor(() => expect(ultima().comparar).toBe("Ninguna"));
    fireEvent.change(screen.getByLabelText("Periodo"), { target: { value: "fechas" } });
    fireEvent.change(screen.getByLabelText("Desde"), { target: { value: "2026-02-01" } });
    await waitFor(() => expect(ultima()).toMatchObject({ desde: "2026-02-01" }));
    const cambios = JSON.parse(new URLSearchParams(rutas.state.location.search).get("diseno")!) as Partial<Diseno>;
    expect(cambios).toMatchObject({ comparar: "Ninguna", periodo: "fechas", desde: "2026-02-01" });
    expect(cambios).not.toHaveProperty("filas");
    expect(screen.getByText("Modificado")).toBeInTheDocument();
    fireEvent.click(boton("Restablecer"));
    await waitFor(() => expect(ultima()).toMatchObject({ comparar: "AnioAnterior" }));
    expect(rutas.state.location.search).toBe("?informe=ventas-cliente");
  });

  it("al ordenar por una columna la segunda vez, al revés", async () => {
    await abrir("/analisis-ventas?informe=ventas-cliente", "Ventas por cliente");
    const t = await tabla();
    fireEvent.click(within(t).getAllByRole("button", { name: /^Diferencia/ })[1]);
    await waitFor(() => expect(ultima()).toMatchObject({ orden: "margen", ordenSobre: "Diferencia", ascendente: false }));
    fireEvent.click(within(await tabla()).getAllByRole("button", { name: /^Diferencia/ })[1]);
    await waitFor(() => expect(ultima()).toMatchObject({ orden: "margen", ascendente: true }));
    fireEvent.click(within(await tabla()).getByRole("button", { name: /^Cliente/ }));
    await waitFor(() => expect(ultima()).toMatchObject({ orden: "cliente", ordenSobre: "Actual", ascendente: true }));
  });

  it("los grupos se pliegan, y desde una fila se filtra, se excluye y se desglosa", async () => {
    await abrir("/analisis-ventas?informe=ventas-comercial", "Ventas por comercial");
    const t = await tabla();
    expect(within(t).getByText("Bar La Plaza")).toBeInTheDocument();
    fireEvent.click(boton("Plegar Ana Sanz"));
    expect(within(t).queryByText("Bar La Plaza")).not.toBeInTheDocument();
    fireEvent.click(boton("Desplegar todo"));
    menuDe("Bar La Plaza", "Filtrar por este valor");
    await waitFor(() => expect(ultima().filtros).toEqual([{ dimension: "cliente", operador: "Igual", valores: [CLIENTE] }]));
    expect(boton("Cliente: Bar La Plaza")).toBeInTheDocument();
    fireEvent.click(boton("Quitar filtro Cliente: Bar La Plaza"));
    await waitFor(() => expect(ultima().filtros).toEqual([]));
    menuDe("Ana Sanz", "Excluir este valor");
    await waitFor(() => expect(ultima().filtros).toEqual([{ dimension: "comercial", operador: "Distinto", valores: ["a"] }]));
    fireEvent.click(boton("Acciones de Ana Sanz"));
    fireEvent.change(screen.getByLabelText("Desglosar por"), { target: { value: "mes" } });
    await waitFor(() => expect(ultima().filas).toEqual(["comercial", "mes", "cliente"]));
  });

  it("los registros de una fila llevan sus filtros y abren su documento", async () => {
    const rutas = await abrir("/analisis-ventas?informe=ventas-comercial", "Ventas por comercial");
    await tabla();
    menuDe("Bar La Plaza", "Registros");
    const ventana = await screen.findByRole("dialog", { name: "Ana Sanz › Bar La Plaza" });
    expect(post).toHaveBeenCalledWith("/informes/analisis/registros", expect.objectContaining({ filtros: [{ dimension: "comercial", operador: "Igual", valores: ["a"] }, { dimension: "cliente", operador: "Igual", valores: [CLIENTE] }] }));
    expect(await within(ventana).findByText("1 registro")).toBeInTheDocument();
    expect(texto(within(ventana).getAllByRole("row")[1])).toBe("FA2026/00000103/02/20261.200,00");
    fireEvent.click(boton("Excel", ventana));
    expect(descargar).toHaveBeenCalledWith("/informes/analisis/registros/excel", expect.stringMatching(/^registros-\d{8}\.xlsx$/), expect.objectContaining({ titulo: "Registros Ana Sanz › Bar La Plaza" }));
    fireEvent.click(boton("FA2026/000001", ventana));
    expect(await screen.findByText("Factura abierta")).toBeInTheDocument();
    expect(rutas.state.location.pathname).toBe("/facturas/f1");
  });

  it("un filtro se añade eligiendo entre los valores que hay y se cambia después", async () => {
    await abrir("/analisis-ventas?informe=ventas-cliente", "Ventas por cliente");
    await tabla();
    fireEvent.click(boton("Añadir filtro"));
    const ventana = screen.getByRole("dialog", { name: "Añadir filtro" });
    fireEvent.change(within(ventana).getByLabelText("Dimensión"), { target: { value: "cliente" } });
    fireEvent.click(await within(ventana).findByLabelText(/Hotel Mirador/));
    expect(texto(within(ventana).getByRole("group", { name: "Valores" }))).toContain("7 Hotel Mirador1.234");
    fireEvent.click(boton("Aplicar", ventana));
    await waitFor(() => expect(ultima().filtros).toEqual([{ dimension: "cliente", operador: "Igual", valores: ["c2"] }]));
    fireEvent.click(await screen.findByRole("button", { name: /^Cliente: / }));
    const otra = screen.getByRole("dialog", { name: "Modificar filtro" });
    fireEvent.change(within(otra).getByLabelText("Condición"), { target: { value: "Contiene" } });
    fireEvent.click(boton("Aplicar", otra));
    expect(await within(otra).findByText("Indica el texto.")).toBeInTheDocument();
    fireEvent.change(within(otra).getByLabelText("Texto"), { target: { value: "bar, hotel" } });
    fireEvent.click(boton("Aplicar", otra));
    await waitFor(() => expect(ultima().filtros).toEqual([{ dimension: "cliente", operador: "Contiene", valores: ["bar", "hotel"] }]));
    expect(boton("Cliente contiene: bar, hotel")).toBeInTheDocument();
  });

  it("el diseño cambia filas, columnas, medidas, condiciones y número de grupos", async () => {
    await abrir("/analisis-ventas?informe=ventas-cliente", "Ventas por cliente");
    await tabla();
    fireEvent.click(boton("Diseño"));
    const panel = screen.getByRole("complementary", { name: "Diseño del informe" });
    fireEvent.change(within(panel).getByLabelText("Añadir a filas"), { target: { value: "comercial" } });
    fireEvent.click(boton("Subir Comercial", panel));
    await waitFor(() => expect(ultima().filas).toEqual(["comercial", "cliente"]));
    fireEvent.click(boton("Quitar Margen", panel));
    fireEvent.change(within(panel).getByLabelText("Valor de la condición"), { target: { value: "1.000,5" } });
    fireEvent.click(within(panel).getAllByRole("button", { name: "Añadir" })[0]);
    fireEvent.change(within(panel).getByLabelText("Número de grupos"), { target: { value: "20" } });
    await waitFor(() => expect(ultima()).toMatchObject({ medidas: ["base"], limite: 20, condiciones: [{ medida: "base", operador: "MayorQue", valor: 1000.5, hasta: null }] }));
    fireEvent.change(within(panel).getByLabelText("Columnas"), { target: { value: "mes" } });
    await waitFor(() => expect(ultima()).toMatchObject({ columna: "mes" }));
    fireEvent.change(within(panel).getByLabelText("Origen de datos"), { target: { value: "pedidos" } });
    await waitFor(() => expect(ultima()).toMatchObject({ datos: "pedidos", columna: null, condiciones: [] }));
  });

  it("se imprime y se exporta lo que se ve; sin permiso, solo se imprime", async () => {
    await abrir("/analisis-ventas?informe=ventas-cliente", "Ventas por cliente");
    await tabla();
    fireEvent.click(boton("Imprimir"));
    fireEvent.click(boton("Excel"));
    expect(descargar).toHaveBeenNthCalledWith(1, "/informes/analisis/pdf", expect.stringMatching(/^ventas-por-cliente-\d{8}\.pdf$/), { consulta: ultima(), titulo: "Ventas por cliente" });
    expect(descargar).toHaveBeenNthCalledWith(2, "/informes/analisis/excel", expect.stringMatching(/\.xlsx$/), expect.anything());
  });

  it("sin permiso de exportación no salen Excel ni CSV", async () => {
    permisos.quitados = ["datos.exportar"];
    await abrir("/analisis-ventas?informe=ventas-cliente", "Ventas por cliente");
    await tabla();
    expect(screen.queryByRole("button", { name: "Excel" })).not.toBeInTheDocument();
    expect(boton("Imprimir")).toBeEnabled();
  });

  it("uno nuevo se guarda con su nombre, compartido o no, y queda abierto", async () => {
    const rutas = await abrir();
    fireEvent.click(boton("Informe nuevo"));
    await screen.findByRole("heading", { level: 1, name: "Informe nuevo" });
    expect(screen.getByRole("complementary", { name: "Diseño del informe" })).toBeInTheDocument();
    await waitFor(() => expect(consultas()).toHaveLength(1));
    fireEvent.click(boton("Guardar como"));
    const ventana = screen.getByRole("dialog", { name: "Guardar informe" });
    fireEvent.click(boton("Guardar", ventana));
    expect(await within(ventana).findByText("Indica el nombre.")).toBeInTheDocument();
    fireEvent.change(within(ventana).getByLabelText("Nombre"), { target: { value: " Ventas de la zona " } });
    fireEvent.click(within(ventana).getByLabelText("Compartir con toda la empresa"));
    guardados = [guardado({ id: "g9", nombre: "Ventas de la zona" })];
    fireEvent.click(boton("Guardar", ventana));
    expect(await screen.findByRole("heading", { level: 1, name: "Ventas de la zona" })).toBeInTheDocument();
    expect(post).toHaveBeenCalledWith("/informes/vistas", expect.objectContaining({ pantalla: "analisis-ventas", nombre: "Ventas de la zona", compartir: true, predeterminada: false }));
    expect(rutas.state.location.search).toBe("?vista=g9");
  });

  it("uno guardado se abre por su dirección y guarda sus cambios", async () => {
    guardados = [guardado()];
    await abrir("/analisis-ventas?vista=g1", "Mis ventas");
    await tabla();
    expect(ultima()).toMatchObject({ filas: ["comercial"], comparar: "Ninguna" });
    expect(boton("Guardar")).toBeDisabled();
    fireEvent.change(screen.getByLabelText("Comparación"), { target: { value: "AnioAnterior" } });
    fireEvent.click(boton("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/informes/vistas/g1", expect.objectContaining({ nombre: "Mis ventas", configuracion: expect.stringContaining('"comparar":"AnioAnterior"') as string })));
    await waitFor(() => expect(screen.queryByText("Modificado")).not.toBeInTheDocument());
  });

  it("sin registros lo dice, y un error del servidor se enseña", async () => {
    post.mockImplementationOnce((_: string, c: Consulta) => Promise.resolve({ ...respuesta(c), filas: [f(0, v("Total"), [0, 0], [0, 0])], grupos: 0 }));
    await abrir("/analisis-ventas?informe=ventas-cliente", "Ventas por cliente");
    expect(await screen.findByText("Sin registros en el periodo.")).toBeInTheDocument();
    expect(boton("Imprimir")).toBeDisabled();
    post.mockRejectedValueOnce(new Error("El periodo no es válido."));
    fireEvent.change(screen.getByLabelText("Periodo"), { target: { value: "mes" } });
    expect(await screen.findByRole("alert")).toHaveTextContent("El periodo no es válido.");
  });
});
