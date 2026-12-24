import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";
import { alcancesDe, porGrupo, resumenFichas, seleccionDe, valoresComunes, type CampoFicha, type FichaTratada, type ResultadoFichas } from "../lib/fichasArticulo";

const { get, post, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), archivo: vi.fn(), permisos: { faltan: [] as string[] } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.faltan.includes(p) } }));

import { ImportarArticulos } from "./ImportarArticulos";
import { Productos } from "./Productos";
import { ARTICULO } from "../lib/articulos.fixture";
import { familiaDePrueba } from "../lib/familias.fixture";

// A8b: importar, exportar, cambiar, copiar y eliminar muchos artículos a la vez.

const campo = (c: Partial<CampoFicha> & { clave: string; nombre: string }): CampoFicha => ({ grupo: "Datos", clase: "Texto", ayuda: null, opciones: [], enBloque: true, exportable: true, ...c });
const CAMPOS: CampoFicha[] = [
  campo({ clave: "codigo", nombre: "Código", enBloque: false }),
  campo({ clave: "nombre", nombre: "Nombre", enBloque: false }),
  campo({ clave: "familia", nombre: "Familia", clase: "Familia", ayuda: "Su código o su nombre." }),
  campo({ clave: "marca", nombre: "Marca", clase: "Marca", ayuda: "Si no existe, se crea." }),
  campo({ clave: "precioVenta", nombre: "Precio de venta", clase: "Numero", grupo: "Precios e impuestos" }),
  campo({ clave: "activo", nombre: "Activo", clase: "SiNo" }),
];
const ficha = (f: Partial<FichaTratada> & { fila: number }): FichaTratada => ({ estado: "Cambia", productoId: "p1", codigo: "LIB", nombre: "Libro técnico", cambios: [], avisos: [], error: null, ...f });
const resultado = (r: Partial<ResultadoFichas>): ResultadoFichas => ({ total: 1, correctas: 1, importadas: 0, previsualizacion: true, errores: [], nuevos: 0, cambian: 0, iguales: 0, omitidos: 0, filas: [], ...r });

const DEL_FICHERO = {
  ...resultado({
    total: 3, correctas: 2, nuevos: 1, cambian: 1, errores: [{ fila: 4, mensaje: "Precio de venta: «x» no es un número." }],
    filas: [
      ficha({ fila: 2, cambios: [{ campo: "Precio de venta", antes: "18", despues: "20" }, { campo: "Marca", antes: "Sur", despues: null }] }),
      ficha({ fila: 3, estado: "Nueva", productoId: null, codigo: "NVO", nombre: "Nuevo", cambios: [{ campo: "Nombre", antes: null, despues: "Nuevo" }] }),
      ficha({ fila: 4, estado: "Error", codigo: "MAL", nombre: "Malo", error: "Precio de venta: «x» no es un número." }),
    ],
  }),
  columnas: [{ indice: 0, nombre: "Ref", ejemplo: "LIB" }, { indice: 1, nombre: "Tarifa", ejemplo: "20" }, { indice: 2, nombre: "Notas mías", ejemplo: "hola" }],
  mapa: { codigo: 0, precioVenta: 1 }, falta: null as string | null,
};
const ARTICULOS = [ARTICULO, { ...ARTICULO, id: "p2", referencia: "CAJA", nombre: "Caja de cartón" }];

function Donde() {
  return <span data-testid="ruta">{useLocation().pathname}</span>;
}
const abrir = (ruta: string) => render(
  <MemoryRouter initialEntries={[ruta]}><ProveedorToast><Donde /><Routes><Route path="/importar-articulos" element={<ImportarArticulos />} /><Route path="/productos" element={<Productos />} /></Routes></ProveedorToast></MemoryRouter>,
);
const cuerpos = (ruta: string) => post.mock.calls.filter((c) => c[0] === ruta).map((c) => c[1] as Record<string, unknown>);
const cambiar = (etiqueta: string, value: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value } });
const pulsar = (name: string | RegExp) => fireEvent.click(screen.getByRole("button", { name }));

beforeEach(() => {
  vi.clearAllMocks();
  permisos.faltan = [];
  get.mockImplementation((ruta: string) => {
    const camino = ruta.split("?")[0];
    if (camino === "/productos/campos") return Promise.resolve(CAMPOS);
    if (camino === "/productos/buscar") return Promise.resolve({ elementos: ARTICULOS, total: 340, pagina: 1, tamanoPagina: 200 });
    if (camino === "/familias") return Promise.resolve([familiaDePrueba({ id: "f1", nombre: "Bebidas", codigo: "BEB" })]);
    return Promise.resolve([]);
  });
  post.mockImplementation((ruta: string, c: { previsualizar?: boolean; mapa?: object | null }) => {
    if (ruta === "/productos/importar") return Promise.resolve({ ...DEL_FICHERO, mapa: c.mapa ?? DEL_FICHERO.mapa, previsualizacion: c.previsualizar });
    if (ruta === "/productos/eliminar") return Promise.resolve({ eliminados: 1, enUso: [{ id: "p2", codigo: "CAJA", nombre: "Caja de cartón", motivo: "Está en 3 facturas." }] });
    if (ruta === "/productos/copiar") return Promise.resolve(resultado({ nuevos: 1, filas: [ficha({ fila: 1, estado: "Nueva", nombre: "Libro técnico (copia)" })] }));
    return Promise.resolve(resultado({ cambian: 1, filas: [ficha({ fila: 1, cambios: [{ campo: "Familia", antes: null, despues: "Bebidas" }] })] }));
  });
  archivo.mockResolvedValue(new Blob(["x"]));
  URL.createObjectURL = vi.fn(() => "blob:x");
  URL.revokeObjectURL = vi.fn();
});

describe("lo que se cambia en muchos artículos", () => {
  it("cuenta lo que se ha hecho", () => {
    expect(resumenFichas(resultado({ nuevos: 1 }))).toBe("1 artículo dado de alta.");
    expect(resumenFichas(resultado({ nuevos: 3, cambian: 12, errores: [{ fila: 1, mensaje: "" }, { fila: 2, mensaje: "" }] }))).toBe("3 artículos dados de alta y 12 cambiados. 2 con error se han quedado sin importar.");
    expect(resumenFichas(resultado({ cambian: 1, errores: [{ fila: 1, mensaje: "" }] }), "cambiar")).toBe("1 artículo cambiado. 1 con error se ha quedado sin cambiar.");
    expect(resumenFichas(resultado({}))).toBe("No ha cambiado ningún artículo.");
  });

  it("ofrece los elegidos, los que se ven y todos los de la búsqueda", () => {
    const alcances = { elegidos: ["a"], visibles: ["a", "b"], total: 340, busqueda: { texto: "caja" } };
    expect(alcancesDe(alcances).map((a) => a.nombre)).toEqual(["Seleccionado", "Los 2 mostrados en la lista", "Los 340 de la búsqueda"]);
    expect(alcancesDe({ ...alcances, elegidos: ["a", "b"], total: 2 }).map((a) => a.valor)).toEqual(["elegidos"]);
    expect([seleccionDe(alcances, "elegidos"), seleccionDe(alcances, "visibles"), seleccionDe(alcances, "busqueda")]).toEqual([{ ids: ["a"] }, { ids: ["a", "b"] }, { texto: "caja" }]);
  });

  it("manda los datos puestos, y vacío solo si se dice", () => {
    expect(valoresComunes([{ campo: "", valor: "", vacio: false }], CAMPOS)).toEqual({ motivo: "Selecciona el dato a modificar." });
    expect(valoresComunes([], CAMPOS, false)).toEqual({ valores: {} });
    expect(valoresComunes([{ campo: "marca", valor: " ", vacio: false }], CAMPOS)).toEqual({ motivo: "Indica el valor de «Marca»." });
    expect(valoresComunes([{ campo: "marca", valor: "", vacio: true }, { campo: "precioVenta", valor: " 3,5 ", vacio: false }], CAMPOS)).toEqual({ valores: { marca: null, precioVenta: "3,5" } });
    expect(porGrupo(CAMPOS).map((g) => [g.grupo, g.campos.length])).toEqual([["Datos", 5], ["Precios e impuestos", 1]]);
  });
});

describe("Importar artículos", () => {
  const elegir = async () => {
    abrir("/importar-articulos");
    await screen.findByRole("heading", { name: "Importar artículos" });
    fireEvent.change(screen.getByLabelText("Fichero de Excel o CSV"), { target: { files: [new File(["Ref;Tarifa"], "marzo.csv")] } });
    return screen.findByRole("table", { name: "Detalle por artículo" });
  };

  it("enseña qué pasaría con cada fila y no importa hasta que se pide", async () => {
    const tabla = await elegir();
    const [, cambia, nueva, mala] = within(tabla).getAllByRole("row").map((f) => (f.textContent ?? "").replace(/\s+/g, " "));
    expect(cambia).toContain("Precio de venta 18 → 20");
    expect(cambia).toContain("Marca Sur → vacío");
    expect(nueva).toContain("Nombre Nuevo");
    expect(mala).toContain("«x» no es un número.");
    expect(cuerpos("/productos/importar").every((c) => c.previsualizar === true)).toBe(true);
    expect(cuerpos("/productos/importar")[0]).toMatchObject({ siYaExiste: "Actualizar", soloExistentes: false, vaciosBorran: false, nombre: "marzo.csv" });

    pulsar(/^Con error/);
    expect(within(tabla).getAllByRole("row")).toHaveLength(2);

    pulsar("Importar 2 artículos");
    expect(await screen.findByText("1 artículo dado de alta y 1 cambiado. 1 con error se ha quedado sin importar.")).toBeTruthy();
    expect(cuerpos("/productos/importar").pop()).toMatchObject({ previsualizar: false });
  });

  it("dice qué columnas no se usan y deja cambiar qué dato es cada una", async () => {
    await elegir();
    expect(screen.getByText("Columnas reconocidas: 2 de 3. Sin usar: Notas mías.")).toBeTruthy();
    pulsar("Ver o modificar");
    // «Tarifa» pasa a ser la marca, y el precio de venta se queda sin columna.
    fireEvent.change(screen.getByLabelText(/^Tarifa/), { target: { value: "marca" } });
    await waitFor(() => expect(cuerpos("/productos/importar").pop()!.mapa).toEqual({ codigo: 0, marca: 1 }));
    // Un dato que ya estaba en otra columna se quita de ella.
    await waitFor(() => expect((screen.getByLabelText(/^Tarifa/) as HTMLSelectElement).value).toBe("marca"));
    fireEvent.change(screen.getByLabelText(/^Notas mías/), { target: { value: "codigo" } });
    await waitFor(() => expect(cuerpos("/productos/importar").pop()!.mapa).toEqual({ codigo: 2, marca: 1 }));
  });

  it("se elige si se dan de alta, si se cambian y si lo vacío se borra", async () => {
    await elegir();
    fireEvent.click(screen.getByLabelText("Las celdas vacías borran el dato del artículo"));
    await waitFor(() => expect(cuerpos("/productos/importar").pop()).toMatchObject({ vaciosBorran: true }));
    cambiar("Acción", "Existentes");
    await waitFor(() => expect(cuerpos("/productos/importar").pop()).toMatchObject({ siYaExiste: "Actualizar", soloExistentes: true, vaciosBorran: true }));
    cambiar("Acción", "Nuevos");
    await waitFor(() => expect(cuerpos("/productos/importar").pop()).toMatchObject({ siYaExiste: "Omitir", soloExistentes: false, vaciosBorran: false }));
    expect(screen.queryByLabelText("Una celda vacía quita ese dato del artículo")).toBeNull();
  });

  it("si falta una columna necesaria enseña las columnas y no deja importar", async () => {
    post.mockResolvedValue({ ...DEL_FICHERO, falta: "Indica en qué columna está el nombre.", filas: [] });
    abrir("/importar-articulos");
    fireEvent.change(await screen.findByLabelText("Fichero de Excel o CSV"), { target: { files: [new File(["a"], "a.csv")] } });
    expect(await screen.findByText("Indica en qué columna está el nombre.")).toBeTruthy();
    expect(screen.getByLabelText(/^Tarifa/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: /^Importar \d/ })).toBeNull();
  });

  it("descarga la plantilla, y sin permiso no se puede importar", async () => {
    const { unmount } = abrir("/importar-articulos");
    pulsar("Descargar la plantilla");
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/productos/importar/plantilla"));
    unmount();
    permisos.faltan = ["producto.gestionar"];
    abrir("/importar-articulos");
    expect(screen.getByRole("alert").textContent).toContain("Sin permiso");
    expect(screen.queryByLabelText("Fichero de Excel o CSV")).toBeNull();
  });
});

describe("Muchos artículos desde la lista", () => {
  const conElegidos = async (...nombres: string[]) => {
    abrir("/productos");
    await screen.findByText("Caja de cartón");
    for (const n of nombres) fireEvent.click(screen.getByLabelText(`Seleccionar ${n}`));
  };

  it("marcar uno no abre su ficha, y la casilla de arriba marca los que se ven", async () => {
    await conElegidos(ARTICULO.nombre);
    const barra = screen.getByRole("toolbar", { name: "Con los artículos seleccionados" });
    expect(barra.textContent).toContain("1 elegido");
    fireEvent.click(screen.getByLabelText("Seleccionar todos los artículos"));
    expect(barra.textContent).toContain("2 elegidos");
    pulsar("Quitar la selección");
    expect(screen.queryByRole("toolbar", { name: "Con los artículos seleccionados" })).toBeNull();
  });

  it("pone el mismo dato en todos, enseñando antes qué cambia", async () => {
    await conElegidos(ARTICULO.nombre);
    pulsar("Cambiar datos");
    await screen.findByLabelText("Dato");
    expect(within(screen.getByLabelText("Dato")).queryByRole("option", { name: "Código" })).toBeNull();
    cambiar("Dato", "familia");
    await screen.findByRole("option", { name: "Bebidas" });
    fireEvent.change(within(screen.getByRole("dialog")).getByLabelText("Familia"), { target: { value: "BEB" } });
    fireEvent.click(await screen.findByRole("button", { name: "Cambiar 1 artículo" }));
    await waitFor(() => expect(cuerpos("/productos/modificar").pop()).toEqual({ seleccion: { ids: [ARTICULO.id] }, valores: { familia: "BEB" }, previsualizar: false }));
    expect(cuerpos("/productos/modificar")[0]).toMatchObject({ previsualizar: true });
    expect(await screen.findByText("1 artículo cambiado.")).toBeTruthy();
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("copia los elegidos cambiando algo del nombre", async () => {
    await conElegidos(ARTICULO.nombre);
    pulsar("Copiar");
    cambiar("Cambiar en el nombre", "2026");
    cambiar("Por", "2027");
    fireEvent.click(await screen.findByRole("button", { name: "Dar de alta 1 artículo" }));
    await waitFor(() => expect(cuerpos("/productos/copiar").pop()).toEqual({ seleccion: { ids: [ARTICULO.id] }, buscar: "2026", por: "2027", valores: {}, previsualizar: false }));
  });

  it("da de baja los elegidos", async () => {
    await conElegidos(ARTICULO.nombre, "Caja de cartón");
    pulsar("Dar de baja");
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Dar de baja" }));
    await waitFor(() => expect(cuerpos("/productos/modificar")).toEqual([{ seleccion: { ids: [ARTICULO.id, "p2"] }, valores: { activo: "No" }, previsualizar: false }]));
  });

  it("de los que no se pueden eliminar dice por qué y ofrece darlos de baja", async () => {
    await conElegidos(ARTICULO.nombre, "Caja de cartón");
    pulsar("Eliminar");
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Eliminar" }));
    const dialogo = await screen.findByRole("dialog", { name: "No se han podido eliminar" });
    expect(dialogo.textContent).toContain("Está en 3 facturas.");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Dar de baja el artículo" }));
    await waitFor(() => expect(cuerpos("/productos/modificar")).toEqual([{ seleccion: { ids: ["p2"] }, valores: { activo: "No" }, previsualizar: false }]));
  });

  it("exporta toda la búsqueda con los grupos de datos que se quieran", async () => {
    await conElegidos();
    pulsar("Exportar fichas");
    fireEvent.click(await screen.findByLabelText("Precios e impuestos"));
    cambiar("Artículos", "busqueda");
    fireEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Exportar" }));
    await waitFor(() => expect(post.mock.calls.length + archivo.mock.calls.length).toBeGreaterThan(0));
    const llamada = [...archivo.mock.calls, ...post.mock.calls].find((c) => c[0] === "/productos/exportar")!;
    expect(JSON.stringify(llamada)).toContain('"grupos":["Datos"]');
    expect(JSON.stringify(llamada)).toContain('"caracteristicas":[]');
  });

  it("quien solo consulta imprime etiquetas de los que elige, pero ni los cambia ni importa", async () => {
    permisos.faltan = ["producto.gestionar", "datos.exportar"];
    abrir("/productos");
    await screen.findByText("Caja de cartón");
    fireEvent.click(screen.getByLabelText("Seleccionar todos los artículos"));
    expect(screen.getByRole("button", { name: "Etiquetas" })).toBeInTheDocument();
    for (const nombre of ["Cambiar datos", "Copiar", "Eliminar"]) expect(screen.queryByRole("button", { name: nombre })).toBeNull();
    for (const nombre of ["Importar", "Exportar fichas", "+ Nuevo artículo"]) expect(screen.queryByRole("button", { name: nombre })).toBeNull();
  });

  it("«Importar» lleva a su página", async () => {
    await conElegidos();
    pulsar("Importar");
    expect(screen.getByTestId("ruta").textContent).toBe("/importar-articulos");
  });
});
