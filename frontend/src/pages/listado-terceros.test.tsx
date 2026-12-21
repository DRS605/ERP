import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import {
  cambiarClase,
  claseDeTexto,
  consultaListado,
  cuenta,
  filtrosListadoIniciales,
  hayFiltros,
  nombreArchivoListado,
  rangoInvalido,
  rutaDescarga,
  type LineaListadoTerceros,
  type ListadoTerceros as Listado,
} from "../lib/listadoTerceros";

const { get, archivo } = vi.hoisted(() => ({ get: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, archivo } }));

import { ListadoTerceros } from "./ListadoTerceros";

// T7e3a: listado de terceros con filtros, agrupación, impreso, detalle de datos y exportación.

const linea = (l: Partial<LineaListadoTerceros> & Pick<LineaListadoTerceros, "id" | "nombre">): LineaListadoTerceros => ({
  sujetoId: null, codigo: null, nombreComercial: null, nif: null, calle: null, codigoPostal: null, poblacion: null, provincia: null, pais: "ES",
  telefono: null, movil: null, email: null, web: null, contacto: null, comercialId: null, comercial: null, zonaId: null, zona: null, tipo: null,
  formaPago: null, activo: true, fechaAlta: "2026-01-10", fechaBaja: null, potencial: false, esAcreedor: false, tipoAcreedor: null, bloqueo: null,
  motivoBloqueo: null, domicilio: null, ...l,
});

const ALFA = linea({
  id: "c1", codigo: "10", nombre: "Alfa Hostelería SL", nombreComercial: "Bar Alfa", nif: "B12345678", calle: "Calle de Colón 24", codigoPostal: "46004",
  poblacion: "Valencia", provincia: "Valencia", telefono: "963 512 400", email: "facturas@alfa.es", contacto: "Elena Navarro (Directora financiera)",
  comercialId: "co1", comercial: "Ana Vega", zonaId: "z1", zona: "Ruta Norte", tipo: "Hostelería", bloqueo: "Aviso", motivoBloqueo: "Revisar el riesgo",
});
const BETA = linea({
  id: "c2", codigo: "2", nombre: "Beta Distribución SL", calle: "Avenida de Navarra 120", codigoPostal: "50011", poblacion: "Zaragoza", provincia: "Zaragoza",
  movil: "676 120 450", comercialId: "co1", comercial: "Ana Vega",
});
const GAMMA = linea({ id: "c3", codigo: "30", nombre: "Gamma Talleres SA", codigoPostal: "44600", poblacion: "Alcañiz", provincia: "Teruel", email: "taller@gamma.es", potencial: true });
const DELTA = linea({ id: "c4", codigo: "40", nombre: "Delta Valencia SL", codigoPostal: "46004", poblacion: "Valencia", provincia: "Valencia/València" });

const resumen = (ls: LineaListadoTerceros[]) => ({
  total: ls.length,
  conEmail: ls.filter((l) => l.email).length,
  conTelefono: ls.filter((l) => l.telefono || l.movil).length,
  conBloqueo: ls.filter((l) => l.bloqueo).length,
  deBaja: ls.filter((l) => !l.activo).length,
  potenciales: ls.filter((l) => l.potencial).length,
});

const CLIENTES: Listado = {
  clase: "Clientes", titulo: "Listado de clientes", fecha: "2026-12-21", agrupacion: "Ninguna", orden: "Nombre", filtros: [],
  grupos: [{ clave: "todos", nombre: "Todos", terceros: [ALFA, BETA, GAMMA, DELTA] }], resumen: resumen([ALFA, BETA, GAMMA, DELTA]),
};

const POR_COMERCIAL: Listado = {
  ...CLIENTES,
  agrupacion: "Comercial",
  grupos: [
    { clave: "co1", nombre: "Ana Vega", terceros: [ALFA, BETA] },
    { clave: "sin", nombre: "Sin comercial", terceros: [GAMMA] },
  ],
};

const GESTORIA = linea({ id: "p2", codigo: "A1", nombre: "Gestoría Martínez", esAcreedor: true, tipoAcreedor: "Profesional", tipo: "Asesoría", email: "despacho@gestoria.es" });
const HORTALIZAS = linea({ id: "p1", codigo: "P1", nombre: "Hortalizas del Ebro SL", activo: false, fechaBaja: "2026-11-30" });
const PROVEEDORES: Listado = {
  clase: "ProveedoresYAcreedores", titulo: "Listado de proveedores y acreedores", fecha: "2026-12-21", agrupacion: "Ninguna", orden: "Nombre",
  filtros: ["Incluye bajas"], grupos: [{ clave: "todos", nombre: "Todos", terceros: [GESTORIA, HORTALIZAS] }], resumen: resumen([GESTORIA, HORTALIZAS]),
};

function responder(ruta: string) {
  if (ruta === "/comerciales") return Promise.resolve([{ id: "co1", nombre: "Ana Vega", activo: true }, { id: "co2", nombre: "Luis Pardo", activo: false }]);
  if (ruta === "/zonas-reparto") return Promise.resolve([{ id: "z1", nombre: "Ruta Norte", activa: true }]);
  if (ruta === "/tipos-tercero")
    return Promise.resolve([
      { id: "t1", nombre: "Hostelería", ambito: "Cliente", activo: true },
      { id: "t2", nombre: "Asesoría", ambito: "Proveedor", activo: true },
      { id: "t3", nombre: "Mixto", ambito: "Ambos", activo: true },
    ]);
  if (ruta === "/proveedores/tipos-acreedor") return Promise.resolve([{ tipo: "Profesional", nombre: "Profesional independiente" }, { tipo: "Arrendador", nombre: "Arrendador" }]);
  if (ruta.startsWith("/informes/terceros")) {
    const clase = new URLSearchParams(ruta.split("?")[1] ?? "").get("clase");
    if (clase === "Proveedores") return Promise.resolve({ ...PROVEEDORES, clase, titulo: "Listado de proveedores", grupos: [{ clave: "todos", nombre: "Todos", terceros: [HORTALIZAS] }] });
    return Promise.resolve(clase ? PROVEEDORES : ruta.includes("agrupar=Comercial") ? POR_COMERCIAL : CLIENTES);
  }
  return Promise.reject(new Error(`ruta inesperada ${ruta}`));
}

function Destino() {
  const loc = useLocation();
  return <p>Destino {loc.pathname + loc.search}</p>;
}

function pintar(inicial = "/listado-terceros") {
  return render(
    <MemoryRouter initialEntries={[inicial]}>
      <Routes>
        <Route path="/listado-terceros" element={<ListadoTerceros />} />
        <Route path="/clientes/:id" element={<Destino />} />
        <Route path="/acreedores/:id" element={<Destino />} />
        <Route path="/proveedores/:id" element={<Destino />} />
      </Routes>
    </MemoryRouter>,
  );
}

const ultimaConsulta = () => {
  const llamadas = get.mock.calls.map((c) => String(c[0])).filter((r) => r.startsWith("/informes/terceros"));
  return llamadas[llamadas.length - 1];
};

beforeEach(() => {
  get.mockReset();
  archivo.mockReset();
  get.mockImplementation(responder);
  archivo.mockResolvedValue(new Blob(["%PDF-1.4"], { type: "application/pdf" }));
  URL.createObjectURL = vi.fn(() => "blob:listado");
  URL.revokeObjectURL = vi.fn();
});

describe("Listado de terceros", () => {
  it("muestra las cifras y una fila por cliente con su domicilio, teléfonos, email, contacto y situación", async () => {
    pintar();

    const tabla = await screen.findByRole("table", { name: "Listado de clientes" });
    const cifras = screen.getByLabelText("Cifras del listado");
    expect(within(cifras).getByText("Clientes").closest(".cifra-riesgo")?.textContent).toContain("4");
    expect(within(cifras).getByText("Con email").closest(".cifra-riesgo")?.textContent).toContain("2 sin email");
    expect(within(cifras).getByText("Potenciales").closest(".cifra-riesgo")?.textContent).toContain("1");

    const filas = within(tabla).getAllByRole("row");
    expect(filas).toHaveLength(6);
    expect(within(tabla).getByRole("columnheader", { name: "Comercial / zona" })).toBeTruthy();

    const alfa = within(tabla).getByRole("button", { name: "Abrir la ficha de Alfa Hostelería SL" }).closest("tr") as HTMLElement;
    expect(within(alfa).getByText("Bar Alfa · B12345678")).toBeTruthy();
    expect(within(alfa).getByText("46004 Valencia")).toBeTruthy();
    expect(within(alfa).getByText("963 512 400")).toBeTruthy();
    expect(within(alfa).getByRole("link", { name: "facturas@alfa.es" }).getAttribute("href")).toBe("mailto:facturas@alfa.es");
    expect(within(alfa).getByText("Elena Navarro (Directora financiera)")).toBeTruthy();
    expect(within(alfa).getByText("Ruta Norte")).toBeTruthy();
    expect(within(alfa).getByText("Aviso").getAttribute("title")).toBe("Revisar el riesgo");

    const beta = within(tabla).getByRole("button", { name: "Abrir la ficha de Beta Distribución SL" }).closest("tr") as HTMLElement;
    expect(within(beta).getByText("676 120 450")).toBeTruthy();
    expect(within(beta).getByText("Sin zona")).toBeTruthy();
    const gamma = within(tabla).getByRole("button", { name: "Abrir la ficha de Gamma Talleres SA" }).closest("tr") as HTMLElement;
    expect(within(gamma).getByText("44600 Alcañiz (Teruel)")).toBeTruthy();
    expect(within(gamma).getByText("Sin comercial")).toBeTruthy();
    expect(within(gamma).getByText("Potencial")).toBeTruthy();
    const delta = within(tabla).getByRole("button", { name: "Abrir la ficha de Delta Valencia SL" }).closest("tr") as HTMLElement;
    expect(within(delta).getByText("46004 Valencia")).toBeTruthy();
    expect(filas[5].textContent).toBe("Total · 4 clientes");
  });

  it("pide el listado con los filtros elegidos y solo ofrece tipos de cliente", async () => {
    pintar();
    await screen.findByRole("table", { name: "Listado de clientes" });
    expect(ultimaConsulta()).toBe("/informes/terceros");

    await waitFor(() => expect(screen.getByRole("option", { name: "Ana Vega" })).toBeTruthy());
    expect(screen.getByRole("option", { name: "Luis Pardo (baja)" })).toBeTruthy();
    expect(screen.queryByRole("option", { name: "Asesoría" })).toBeNull();
    expect(screen.getByRole("option", { name: "Mixto" })).toBeTruthy();
    expect(screen.queryByLabelText("Tipo de acreedor")).toBeNull();

    fireEvent.change(screen.getByRole("searchbox", { name: "Buscar" }), { target: { value: "alfa" } });
    fireEvent.change(screen.getByLabelText("Comercial"), { target: { value: "co1" } });
    fireEvent.change(screen.getByLabelText("Zona de reparto"), { target: { value: "sin" } });
    fireEvent.change(screen.getByLabelText("Tipo de cliente"), { target: { value: "Hostelería" } });
    fireEvent.change(screen.getByLabelText("Provincia"), { target: { value: "Valencia/València" } });
    fireEvent.change(screen.getByLabelText("C. P. desde"), { target: { value: "46000" } });
    fireEvent.change(screen.getByLabelText("C. P. hasta"), { target: { value: "46999" } });
    fireEvent.change(screen.getByLabelText("Alta desde"), { target: { value: "2026-01-01" } });
    fireEvent.change(screen.getByLabelText("Email"), { target: { value: "si" } });
    fireEvent.click(screen.getByRole("button", { name: "Todos" }));
    fireEvent.click(screen.getByRole("button", { name: "Sin potenciales" }));
    fireEvent.click(screen.getByLabelText("Con bloqueo o aviso"));
    fireEvent.change(screen.getByLabelText("Ordenar por"), { target: { value: "CodigoPostal" } });

    await waitFor(() =>
      expect(ultimaConsulta()).toBe(
        "/informes/terceros?texto=alfa&comercial=co1&zona=sin&tipo=Hosteler%C3%ADa&provincia=Valencia%2FVal%C3%A8ncia&cpDesde=46000&cpHasta=46999"
          + "&altaDesde=2026-01-01&estado=Todos&potenciales=Excluir&soloBloqueados=true&conEmail=true&orden=CodigoPostal",
      ),
    );

    fireEvent.click(screen.getByRole("button", { name: "Quitar filtros" }));
    await waitFor(() => expect(ultimaConsulta()).toBe("/informes/terceros?orden=CodigoPostal"));
    expect(screen.queryByRole("button", { name: "Quitar filtros" })).toBeNull();
  });

  it("cambia a proveedores y acreedores: quita los filtros de clientes y ofrece el tipo de acreedor", async () => {
    pintar();
    await screen.findByRole("table", { name: "Listado de clientes" });
    fireEvent.change(screen.getByLabelText("Comercial"), { target: { value: "co1" } });
    fireEvent.change(screen.getByLabelText("Agrupar por"), { target: { value: "Comercial" } });
    await screen.findByRole("rowgroup", { name: "Ana Vega" });

    fireEvent.click(screen.getByRole("button", { name: "Proveedores y acreedores" }));

    const tabla = await screen.findByRole("table", { name: "Listado de proveedores y acreedores" });
    expect(ultimaConsulta()).toBe("/informes/terceros?clase=ProveedoresYAcreedores");
    expect(screen.getByRole("button", { name: "Proveedores y acreedores" }).getAttribute("aria-pressed")).toBe("true");
    expect(screen.queryByLabelText("Comercial")).toBeNull();
    expect(screen.queryByRole("button", { name: "Sin potenciales" })).toBeNull();
    expect(screen.getByLabelText("Tipo de proveedor")).toBeTruthy();
    expect(screen.getByRole("option", { name: "Asesoría" })).toBeTruthy();
    expect(screen.queryByRole("option", { name: "Comercial" })).toBeNull();
    expect(screen.getByText("Incluye bajas")).toBeTruthy();
    expect(within(tabla).queryByRole("columnheader", { name: "Comercial / zona" })).toBeNull();
    const gestoria = within(tabla).getByRole("button", { name: "Abrir la ficha de Gestoría Martínez" }).closest("tr") as HTMLElement;
    expect(within(gestoria).getByText("Acreedor · Asesoría")).toBeTruthy();
    const hortalizas = within(tabla).getByRole("button", { name: "Abrir la ficha de Hortalizas del Ebro SL" }).closest("tr") as HTMLElement;
    expect(within(hortalizas).getByText("Baja")).toBeTruthy();
    expect(within(screen.getByLabelText("Cifras del listado")).getByText("De baja").closest(".cifra-riesgo")?.textContent).toContain("1");

    fireEvent.change(screen.getByLabelText("Tipo de acreedor"), { target: { value: "Profesional" } });
    await waitFor(() => expect(ultimaConsulta()).toBe("/informes/terceros?clase=ProveedoresYAcreedores&tipoAcreedor=Profesional"));

    fireEvent.click(within(tabla).getByRole("button", { name: "Abrir la ficha de Gestoría Martínez" }));
    expect(await screen.findByText("Destino /acreedores/p2")).toBeTruthy();
  });

  it("abre en la clase de la dirección (?clase=proveedores)", async () => {
    pintar("/listado-terceros?clase=proveedores");
    await screen.findByRole("table", { name: "Listado de proveedores" });
    expect(ultimaConsulta()).toBe("/informes/terceros?clase=Proveedores");
    expect(screen.getByRole("button", { name: "Proveedores" }).getAttribute("aria-pressed")).toBe("true");
  });

  it("agrupa con una fila de cabecera por grupo y la columna enseña la zona", async () => {
    pintar();
    await screen.findByRole("table", { name: "Listado de clientes" });

    fireEvent.change(screen.getByLabelText("Agrupar por"), { target: { value: "Comercial" } });

    const ana = await screen.findByRole("rowgroup", { name: "Ana Vega" });
    expect(within(ana).getByRole("rowheader").textContent).toBe("Ana Vega 2 clientes");
    expect(within(screen.getByRole("table", { name: "Listado de clientes" })).getByRole("columnheader", { name: "Zona" })).toBeTruthy();
    expect(within(screen.getByRole("rowgroup", { name: "Sin comercial" })).getByText("Gamma Talleres SA")).toBeTruthy();
    expect(within(ana).queryByText("Ana Vega", { selector: "td" })).toBeNull();
  });

  it("abre la ficha del cliente", async () => {
    pintar();
    fireEvent.click(await screen.findByRole("button", { name: "Abrir la ficha de Alfa Hostelería SL" }));
    expect(await screen.findByText("Destino /clientes/c1")).toBeTruthy();
  });

  it("imprime el listado y el detalle y exporta el CSV con los mismos filtros", async () => {
    const clic = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => {});
    pintar();
    await screen.findByRole("table", { name: "Listado de clientes" });
    fireEvent.click(screen.getByLabelText("Con bloqueo o aviso"));
    await waitFor(() => expect(ultimaConsulta()).toBe("/informes/terceros?soloBloqueados=true"));

    fireEvent.click(screen.getByRole("button", { name: "Imprimir" }));
    await waitFor(() => expect(clic).toHaveBeenCalledTimes(1));
    expect(archivo).toHaveBeenLastCalledWith("/informes/terceros/pdf?soloBloqueados=true");
    expect((clic.mock.contexts[0] as HTMLAnchorElement).download).toBe("listado-clientes-20261221.pdf");

    await waitFor(() => expect(screen.getByRole("button", { name: "Imprimir detalle" })).toHaveProperty("disabled", false));
    fireEvent.click(screen.getByLabelText("Una ficha por hoja"));
    fireEvent.click(screen.getByRole("button", { name: "Imprimir detalle" }));
    await waitFor(() => expect(clic).toHaveBeenCalledTimes(2));
    expect(archivo).toHaveBeenLastCalledWith("/informes/terceros/detalle/pdf?soloBloqueados=true&unaPorPagina=true");
    expect((clic.mock.contexts[1] as HTMLAnchorElement).download).toBe("detalle-clientes-20261221.pdf");

    await waitFor(() => expect(screen.getByRole("button", { name: "Exportar CSV" })).toHaveProperty("disabled", false));
    fireEvent.click(screen.getByRole("button", { name: "Exportar CSV" }));
    await waitFor(() => expect(clic).toHaveBeenCalledTimes(3));
    expect(archivo).toHaveBeenLastCalledWith("/informes/terceros/csv?soloBloqueados=true");
    expect((clic.mock.contexts[2] as HTMLAnchorElement).download).toBe("listado-clientes-20261221.csv");
    clic.mockRestore();
  });

  it("no pide el listado con el código postal al revés y lo avisa", async () => {
    pintar();
    await screen.findByRole("table", { name: "Listado de clientes" });
    const antes = get.mock.calls.length;

    fireEvent.change(screen.getByLabelText("C. P. desde"), { target: { value: "50000" } });
    fireEvent.change(screen.getByLabelText("C. P. hasta"), { target: { value: "46000" } });

    expect(await screen.findByText("El código postal inicial es posterior al final.")).toBeTruthy();
    expect(screen.getByRole("button", { name: "Imprimir" })).toHaveProperty("disabled", true);
    await new Promise((r) => setTimeout(r, 300));
    expect(get.mock.calls.length).toBe(antes);
  });

  it("dice que ningún tercero cumple los filtros", async () => {
    get.mockImplementation((ruta: string) =>
      ruta.startsWith("/informes/terceros")
        ? Promise.resolve({ ...CLIENTES, filtros: ["Con «zeta»"], grupos: [{ clave: "todos", nombre: "Todos", terceros: [] }], resumen: resumen([]) })
        : responder(ruta),
    );
    pintar();
    expect(await screen.findByText("Ningún tercero cumple los filtros.")).toBeTruthy();
    expect(screen.getByText("Con «zeta»")).toBeTruthy();
    expect(screen.queryByRole("table", { name: "Listado de clientes" })).toBeNull();
  });
});

describe("Consulta del listado de terceros", () => {
  it("solo lleva lo que se ha cambiado y lo que se aplica a la clase", () => {
    expect(consultaListado(filtrosListadoIniciales())).toBe("");
    expect(consultaListado(filtrosListadoIniciales("Acreedores"))).toBe("?clase=Acreedores");
    const mezcla = { ...filtrosListadoIniciales("Proveedores"), comercial: "co1", potenciales: "Solo" as const, tipoAcreedor: "Profesional" as const, email: "no" as const };
    expect(consultaListado(mezcla)).toBe("?clase=Proveedores&conEmail=false");
  });

  it("al cambiar de clase quita lo que no se aplica", () => {
    const f = { ...filtrosListadoIniciales(), comercial: "co1", zona: "sin", tipo: "Hostelería", potenciales: "Solo" as const, agrupar: "Zona" as const, provincia: "Teruel" };
    const proveedores = cambiarClase(f, "Proveedores");
    expect(proveedores).toMatchObject({ clase: "Proveedores", comercial: "", zona: "", tipo: "", potenciales: "Incluir", agrupar: "Ninguna", provincia: "Teruel" });
    const acreedores = cambiarClase({ ...proveedores, tipo: "Asesoría", agrupar: "Tipo" }, "Acreedores");
    expect(acreedores).toMatchObject({ tipo: "Asesoría", agrupar: "Tipo" });
    expect(cambiarClase({ ...acreedores, tipoAcreedor: "Profesional" }, "Proveedores").tipoAcreedor).toBe("");
  });

  it("reconoce la clase de la dirección, los rangos al revés y si hay filtros", () => {
    expect(claseDeTexto("proveedoresyacreedores")).toBe("ProveedoresYAcreedores");
    expect(claseDeTexto("bancos")).toBeNull();
    expect(rangoInvalido({ ...filtrosListadoIniciales(), altaDesde: "2026-12-01", altaHasta: "2026-01-01" })).toBe("La fecha de alta inicial es posterior a la final.");
    expect(rangoInvalido({ ...filtrosListadoIniciales(), cpDesde: "46000" })).toBeNull();
    expect(hayFiltros(filtrosListadoIniciales("Acreedores"))).toBe(false);
    expect(hayFiltros({ ...filtrosListadoIniciales("Acreedores"), orden: "Codigo" })).toBe(false);
    expect(hayFiltros({ ...filtrosListadoIniciales("Acreedores"), pais: "PT" })).toBe(true);
  });

  it("nombra los archivos y las rutas de descarga", () => {
    expect(nombreArchivoListado({ clase: "ProveedoresYAcreedores", fecha: "2026-12-21" }, "detalle")).toBe("detalle-proveedores-y-acreedores-20261221.pdf");
    expect(nombreArchivoListado({ clase: "Clientes", fecha: "2026-12-21" }, "csv")).toBe("listado-clientes-20261221.csv");
    expect(rutaDescarga("detalle", "", true)).toBe("/informes/terceros/detalle/pdf?unaPorPagina=true");
    expect(rutaDescarga("detalle", "?clase=Acreedores")).toBe("/informes/terceros/detalle/pdf?clase=Acreedores");
    expect(cuenta(1, "Acreedores")).toBe("1 acreedor");
    expect(cuenta(2, "ProveedoresYAcreedores")).toBe("2 terceros");
  });
});
