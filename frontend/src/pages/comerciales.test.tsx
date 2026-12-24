import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { sesion } from "../lib/sesion";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Comerciales } from "./Comerciales";
import { pestanaComercial } from "./FichaComercial";
import { ambitoRegla, cuerpoComercial, ErrorComercial, formularioDe, formularioVacio, type Comercial } from "../lib/comerciales";

// T7b1: comercial completo (ficha con pestañas, comisiones particulares por cliente y familia, clientes y traspaso).

function token(permisos: string[]) {
  const carga = btoa(JSON.stringify({ sub: "u1", permiso: permisos })).replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
  return `cabecera.${carga}.firma`;
}
function entrarCon(permisos: string[]) {
  sesion.guardar({
    token: token(permisos),
    usuario: { id: "u1", email: "ana@empresa.es", nombre: "Ana" } as never,
    empresa: { id: "e1", razonSocial: "Empresa SL" } as never,
  });
}

const base: Comercial = {
  id: "m1", codigo: "1", nombre: "Marta Gil", nifFiscal: "12345678Z", sujetoId: "s1", tipo: "Vendedor", email: "marta@empresa.es",
  calle: "C/ Mayor 1", codigoPostal: "46001", poblacion: "Valencia", provincia: "Valencia", pais: "ES", comisionPorcentaje: 5,
  responsableId: null, responsable: null, proveedorId: null, proveedor: null, observaciones: null, activo: true, fechaBaja: null,
  creadoEn: "2026-01-10T10:00:00Z", actualizadoEn: "2026-11-02T10:00:00Z", numClientes: 2, comisiones: [],
};
const MARTA: Comercial = {
  ...base,
  comisiones: [
    { id: "r1", clienteId: null, cliente: null, familiaId: "f1", familia: "Fruta", porcentaje: 8 },
    { id: "r2", clienteId: "c9", cliente: "Cliente Antiguo SL", familiaId: null, familia: null, porcentaje: 3 },
  ],
};
const LUIS: Comercial = { ...base, id: "m2", codigo: "2", nombre: "Luis Pardo", nifFiscal: null, tipo: "Agente", responsableId: "m1", responsable: "Marta Gil", numClientes: 0 };
const VIEJO: Comercial = { ...base, id: "m3", codigo: "3", nombre: "Pedro Baja", activo: false, fechaBaja: "2026-06-30T10:00:00Z", numClientes: 0 };

const CLIENTES_DE_MARTA = [
  { id: "c1", codigo: "10", nombre: "Mercados Levante SA", nombreComercial: null, poblacion: "Valencia", activo: true },
  { id: "c2", codigo: "11", nombre: "Frutas Turia SL", nombreComercial: "Turia", poblacion: "Paterna", activo: true },
];

function respuesta(ruta: string) {
  if (ruta === "/comerciales") return Promise.resolve([MARTA, LUIS, VIEJO]);
  if (ruta === "/comerciales/m1") return Promise.resolve(MARTA);
  if (ruta === "/comerciales/m2") return Promise.resolve(LUIS);
  if (ruta === "/comerciales/m1/clientes") return Promise.resolve(CLIENTES_DE_MARTA);
  if (ruta === "/comerciales/siguiente-codigo") return Promise.resolve({ codigo: "4" });
  if (ruta === "/clientes") return Promise.resolve([{ id: "c1", codigo: "10", nombre: "Mercados Levante SA", activo: true }]);
  if (ruta === "/familias") return Promise.resolve([{ id: "f1", nombre: "Fruta", rutaCompleta: "Fruta", activo: true }, { id: "f2", nombre: "Cítricos", rutaCompleta: "Fruta / Cítricos", activo: true }]);
  if (ruta.startsWith("/proveedores?clase=acreedor")) return Promise.resolve([{ id: "p1", codigo: "40", nombre: "Agentes Torres SL", activo: true }]);
  if (ruta === "/proveedores/tipos-acreedor")
    return Promise.resolve([{ tipo: "Comisionista", nombre: "Comisionista", descripcion: "", cuentaGasto: "623", regimenIva: "General", codigoIvaDefecto: null, irpfPersonaFisica: 15, irpfEntidad: 0, claveRetencion: "G01" }]);
  if (ruta.startsWith("/sujetos/") && ruta.endsWith("/contactabilidad")) return Promise.resolve({ sujetoId: "s1", emails: [], contactos: [], direcciones: [], fichas: [] });
  if (ruta.startsWith("/sujetos/identificar")) return Promise.resolve(null);
  return Promise.resolve([]);
}

const montar = () => render(<ProveedorToast><Comerciales /></ProveedorToast>);
const pestana = (nombre: string) => screen.getByRole("tab", { name: new RegExp(`^${nombre}`) });

async function abrir(nombre: string) {
  montar();
  fireEvent.click((await screen.findAllByText(nombre))[0]);
  return screen.findByRole("region");
}

describe("Comercial: lógica de la ficha", () => {
  it("el cuerpo lleva todos los campos y las reglas; un vendedor no lleva acreedor", () => {
    const f = { ...formularioDe(MARTA), proveedorId: "p1", comisionPorcentaje: "4,5" };
    const c = cuerpoComercial(f);
    expect(c).toMatchObject({ codigo: "1", nombre: "Marta Gil", nifFiscal: "12345678Z", tipo: "Vendedor", comisionPorcentaje: 4.5, proveedorId: null, calle: "C/ Mayor 1" });
    expect(c.comisiones).toEqual([{ clienteId: null, familiaId: "f1", porcentaje: 8 }, { clienteId: "c9", familiaId: null, porcentaje: 3 }]);
    expect(cuerpoComercial({ ...f, tipo: "Agente" }).proveedorId).toBe("p1");
  });

  it("rechaza reglas sin ámbito, repetidas o fuera de 0-100 % y señala la pestaña", () => {
    const f = formularioVacio();
    const fallo = (cambio: Partial<typeof f>) => {
      try {
        cuerpoComercial({ ...f, nombre: "Ana", ...cambio });
        return null;
      } catch (e) {
        return e instanceof ErrorComercial ? [e.pestana, e.message] : null;
      }
    };
    expect(fallo({ nombre: " " })?.[0]).toBe("datos");
    expect(fallo({ comisionPorcentaje: "120" })).toEqual(["datos", "Comisión general: el porcentaje va de 0 a 100 %."]);
    expect(fallo({ comisiones: [{ clave: "a", clienteId: "", familiaId: "", porcentaje: "3" }] })?.[0]).toBe("comisiones");
    expect(fallo({ comisiones: [{ clave: "a", clienteId: "c1", familiaId: "", porcentaje: "3" }, { clave: "b", clienteId: "c1", familiaId: "", porcentaje: "4" }] })?.[1])
      .toContain("ya hay otra");
    expect(fallo({ comisiones: [{ clave: "a", clienteId: "c1", familiaId: "", porcentaje: "-1" }] })?.[1]).toContain("Comisión particular 1");
  });

  it("describe el ámbito de cada regla y lleva los errores del servidor a su pestaña", () => {
    expect(ambitoRegla({ clienteId: "c", familiaId: "f" })).toBe("Cliente en la familia");
    expect(ambitoRegla({ clienteId: "c", familiaId: "" })).toBe("Todas las ventas del cliente");
    expect(ambitoRegla({ clienteId: "", familiaId: "f" })).toBe("La familia y sus subfamilias");
    expect(pestanaComercial("Comisión particular 2: ya hay otra para el mismo cliente y familia.")).toBe("comisiones");
    expect(pestanaComercial("El comercial elegido como responsable depende de este.")).toBe("datos");
  });
});

describe("Comerciales: lista y ficha", () => {
  beforeEach(() => {
    get.mockReset(); post.mockReset(); put.mockReset(); del.mockReset();
    get.mockImplementation(respuesta);
    entrarCon(["empresa.ajustes", "gasto.gestionar", "cliente.leer"]);
  });
  afterEach(() => sesion.limpiar());

  it("lista código, clase, NIF, responsable, comisión y clientes; filtra agentes y muestra las bajas a petición", async () => {
    montar();
    const fila = (await screen.findByText("Luis Pardo")).closest("tr")!;
    expect(fila.textContent).toContain("Agente");
    expect(fila.textContent).toContain("Marta Gil");
    expect(screen.getAllByText("Marta Gil")[0].closest("tr")!.textContent).toMatch(/12345678Z.*5 %.*2/);
    expect(screen.queryByText("Pedro Baja")).toBeNull();

    fireEvent.click(screen.getByRole("button", { name: /^Agentes/ }));
    expect(screen.getAllByRole("row").slice(1).map((r) => r.textContent)).toEqual([expect.stringContaining("Luis Pardo")]);
    fireEvent.click(screen.getByRole("button", { name: /^Todos/ }));

    fireEvent.click(screen.getByRole("button", { name: /Incluir bajas/ }));
    expect(screen.getByText("Pedro Baja").closest("tr")!.textContent).toContain("De baja");
  });

  it("abre la ficha completa con sus pestañas y guarda las comisiones particulares", async () => {
    put.mockResolvedValue(MARTA);
    const ficha = await abrir("Marta Gil");
    expect(get).toHaveBeenCalledWith("/comerciales/m1");
    for (const t of ["Datos", "Contacto", "Personas", "Comisiones", "Clientes", "Notas"]) expect(pestana(t)).toBeInTheDocument();
    expect(within(ficha).getByLabelText("Código")).toHaveValue("1");
    expect(within(ficha).getByLabelText("Comisión general (%)")).toHaveValue("5");

    fireEvent.click(pestana("Comisiones"));
    const tabla = screen.getByRole("table", { name: "Comisiones particulares" });
    expect(within(tabla).getAllByRole("row")).toHaveLength(3);
    // La regla de un cliente que ya no se lista conserva su nombre.
    expect(within(tabla).getByLabelText("Cliente de la comisión 2")).toHaveDisplayValue("Cliente Antiguo SL (de baja)");

    fireEvent.click(screen.getByRole("button", { name: "+ Añadir comisión" }));
    fireEvent.change(screen.getByLabelText("Cliente de la comisión 3"), { target: { value: "c1" } });
    fireEvent.change(screen.getByLabelText("Familia de la comisión 3"), { target: { value: "f2" } });
    fireEvent.change(screen.getByLabelText("Porcentaje de la comisión 3"), { target: { value: "10,5" } });
    expect(within(tabla).getAllByRole("row")[3].textContent).toContain("Cliente en la familia");
    fireEvent.click(screen.getByRole("button", { name: "Quitar la comisión 1" }));

    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalled());
    const [ruta, cuerpo] = put.mock.calls[0];
    expect(ruta).toBe("/comerciales/m1");
    expect(cuerpo.comisiones).toEqual([{ clienteId: "c9", familiaId: null, porcentaje: 3 }, { clienteId: "c1", familiaId: "f2", porcentaje: 10.5 }]);
    expect(cuerpo).toMatchObject({ nombre: "Marta Gil", email: "marta@empresa.es", tipo: "Vendedor", comisionPorcentaje: 5 });
  });

  it("una regla sin cliente ni familia no se envía y lleva a la pestaña Comisiones", async () => {
    await abrir("Marta Gil");
    fireEvent.click(pestana("Comisiones"));
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir comisión" }));
    fireEvent.click(pestana("Datos"));
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText(/Comisión particular 3: selecciona el cliente, la familia o ambos/)).toBeInTheDocument();
    expect(pestana("Comisiones")).toHaveAttribute("aria-selected", "true");
    expect(put).not.toHaveBeenCalled();
  });

  it("traspasa los clientes marcados a otro comercial", async () => {
    post.mockResolvedValue({ clientes: 1, destinoId: "m2", destino: "Luis Pardo" });
    await abrir("Marta Gil");
    fireEvent.click(pestana("Clientes"));
    const tabla = await screen.findByRole("table", { name: "Clientes del comercial" });
    expect(within(tabla).getByText("Turia")).toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("Marcar Frutas Turia SL"));
    fireEvent.change(screen.getByLabelText("Traspasar los 1 seleccionados a"), { target: { value: "m2" } });
    fireEvent.click(screen.getByRole("button", { name: "Traspasar" }));
    const dialogo = await screen.findByRole("alertdialog");
    expect(dialogo.textContent).toContain("1 cliente pasará a Luis Pardo");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Traspasar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/comerciales/m1/traspasar-clientes", { destinoId: "m2", clienteIds: ["c2"] }));
    expect(await screen.findByText("1 cliente pasa a Luis Pardo.")).toBeInTheDocument();
  });

  it("un agente sin acreedor puede crear su ficha de acreedor comisionista con la retención propuesta", async () => {
    post.mockResolvedValue({ id: "p7", codigo: "41", nombre: "Luis Pardo" });
    await abrir("Luis Pardo");
    expect(screen.getByLabelText("Facturación de comisiones como")).toHaveValue("");
    fireEvent.change(screen.getByLabelText("NIF"), { target: { value: "12345678Z" } });
    fireEvent.click(screen.getByRole("button", { name: "Crear su ficha de acreedor" }));
    await waitFor(() => expect(post).toHaveBeenCalled());
    const [ruta, cuerpo] = post.mock.calls[0];
    expect(ruta).toBe("/proveedores");
    expect(cuerpo).toMatchObject({ nombre: "Luis Pardo", nifFiscal: "12345678Z", esAcreedor: true, tipoAcreedor: "Comisionista", porcentajeIrpfDefecto: 15, claveRetencion: "G01" });
    await waitFor(() => expect(screen.getByLabelText("Facturación de comisiones como")).toHaveValue("p7"));
  });

  it("un vendedor de la casa no ofrece ficha de acreedor; al pasar a agente sí", async () => {
    await abrir("Marta Gil");
    expect(screen.queryByLabelText("Facturación de comisiones como")).toBeNull();
    fireEvent.change(screen.getByLabelText("Clase"), { target: { value: "Agente" } });
    expect(screen.getByLabelText("Facturación de comisiones como")).toBeInTheDocument();
  });

  it("alta nueva propone el siguiente código", async () => {
    montar();
    await screen.findAllByText("Marta Gil");
    fireEvent.click(screen.getByRole("button", { name: "+ Nuevo comercial" }));
    expect(await screen.findByText("Código 4")).toBeInTheDocument();
    expect(screen.queryByRole("tab", { name: /^Clientes/ })).toBeNull();
  });

  it("dar de baja usa el permiso de ajustes de empresa y la ruta de comerciales", async () => {
    post.mockResolvedValue({ id: "m1", eliminado: false, activo: false });
    await abrir("Marta Gil");
    fireEvent.click(screen.getByRole("button", { name: "Dar de baja" }));
    const dialogo = await screen.findByRole("alertdialog");
    expect(dialogo.textContent).toContain("Los documentos de sus clientes quedarán sin comercial");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Dar de baja" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/comerciales/m1/baja"));
  });
});
