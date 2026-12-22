import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { sesion } from "../lib/sesion";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Transportistas } from "./Transportistas";
import {
  cuerpoTransportista, ErrorTransportista, formularioDe, formularioVacio, normalizarMatricula, pestanaTransportista, vehiculoVacio,
  type Transportista,
} from "../lib/transportistas";

// T7c2a: transportista completo (sujeto, clase, autorización, acreedor de portes, vehículos, conductores, uso y traspaso).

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

const TBA: Transportista = {
  id: "t1", codigo: "TBA", nombre: "Transportes Bajo Aragón SL", nifFiscal: "B44123453", sujetoId: "s1", tipo: "Carretera",
  telefono: "978 830 100", email: "trafico@tba.es", calle: "Pol. La Paz, 12", codigoPostal: "44003", poblacion: "Teruel", provincia: "Teruel", pais: "ES",
  autorizacion: "MDP-44123", proveedorId: "p1", proveedor: "Transportes Bajo Aragón SL", observaciones: null, activo: true, fechaBaja: null,
  creadoEn: "2026-01-10T10:00:00Z", actualizadoEn: "2026-11-02T10:00:00Z",
  vehiculos: [
    { id: "v1", matricula: "1234BCD", tipo: "Tractora", marcaModelo: "Volvo FH 500", taraKg: null, mmaKg: null, cargaUtilKg: null, refrigerado: false, equipoAdr: false, activo: true },
    { id: "v2", matricula: "R5678BBB", tipo: "Semirremolque", marcaModelo: null, taraKg: 7500, mmaKg: 34000, cargaUtilKg: 26500, refrigerado: true, equipoAdr: true, activo: true },
  ],
  conductores: [{ id: "c1", nombre: "Pepe Roca", documento: "12345678Z", telefono: "600111222", permiso: "C+E, CAP", adrHasta: "2028-05-31", activo: true }],
  rutas: 1, clientes: 2, proveedores: 0,
};
const PROPIA: Transportista = {
  ...TBA, id: "t2", codigo: "2", nombre: "Flota propia", nifFiscal: null, tipo: "Propio", telefono: null, proveedorId: null, proveedor: null, autorizacion: null,
  vehiculos: [], conductores: [], rutas: 0, clientes: 0, proveedores: 0,
};
const SEUR: Transportista = { ...PROPIA, id: "t3", codigo: "SEUR", nombre: "Seur", tipo: "Agencia", activo: false, fechaBaja: "2026-06-30T10:00:00Z" };

const USO_TBA = {
  rutas: [{ id: "z1", codigo: "R1", nombre: "Ruta Bajo Aragón", diasTexto: "lunes, miércoles y viernes", activa: true }],
  clientes: [
    { id: "k1", codigo: "10", nombre: "Frutas Alcañiz SL", poblacion: "Alcañiz", activo: true },
    { id: "k2", codigo: "11", nombre: "Conservas Calanda", poblacion: "Calanda", activo: false },
  ],
  proveedores: [],
};

function respuesta(ruta: string) {
  if (ruta === "/transportistas") return Promise.resolve([TBA, PROPIA, SEUR]);
  if (ruta === "/transportistas/t1") return Promise.resolve(TBA);
  if (ruta === "/transportistas/t2") return Promise.resolve(PROPIA);
  if (ruta === "/transportistas/t1/uso") return Promise.resolve(USO_TBA);
  if (ruta === "/transportistas/siguiente-codigo") return Promise.resolve({ codigo: "3" });
  if (ruta.startsWith("/proveedores?clase=acreedor")) return Promise.resolve([{ id: "p1", codigo: "40", nombre: "Transportes Bajo Aragón SL", activo: true }]);
  if (ruta === "/proveedores/tipos-acreedor")
    return Promise.resolve([{ tipo: "Transportista", nombre: "Transportista", descripcion: "", cuentaGasto: "624", regimenIva: "General", codigoIvaDefecto: null, irpfPersonaFisica: 1, irpfEntidad: 0, claveRetencion: "G03" }]);
  if (ruta.startsWith("/sujetos/") && ruta.endsWith("/contactabilidad")) return Promise.resolve({ sujetoId: "s1", emails: [], contactos: [], direcciones: [], fichas: [] });
  if (ruta.startsWith("/sujetos/identificar")) return Promise.resolve(null);
  return Promise.resolve([]);
}

const montar = () => render(<ProveedorToast><Transportistas /></ProveedorToast>);
const pestana = (nombre: string) => screen.getByRole("tab", { name: new RegExp(`^${nombre}`) });

async function abrir(nombre: string) {
  montar();
  fireEvent.click((await screen.findAllByText(nombre))[0]);
  return screen.findByRole("region");
}

describe("Transportista: lógica de la ficha", () => {
  it("el cuerpo lleva la ficha, los vehículos con su id y los conductores", () => {
    const c = cuerpoTransportista({ ...formularioDe(TBA), codigo: " tba " });
    expect(c).toMatchObject({
      codigo: "tba", nombre: "Transportes Bajo Aragón SL", tipo: "Carretera", telefono: "978 830 100", email: "trafico@tba.es", autorizacion: "MDP-44123",
      proveedorId: "p1", calle: "Pol. La Paz, 12", codigoPostal: "44003",
    });
    expect(c.vehiculos).toEqual([
      { id: "v1", matricula: "1234BCD", tipo: "Tractora", marcaModelo: "Volvo FH 500", taraKg: null, mmaKg: null, refrigerado: false, equipoAdr: false, activo: true },
      { id: "v2", matricula: "R5678BBB", tipo: "Semirremolque", marcaModelo: null, taraKg: 7500, mmaKg: 34000, refrigerado: true, equipoAdr: true, activo: true },
    ]);
    expect(c.conductores).toEqual([{ id: "c1", nombre: "Pepe Roca", documento: "12345678Z", telefono: "600111222", permiso: "C+E, CAP", adrHasta: "2028-05-31", activo: true }]);
    // Con medios propios nadie factura los portes.
    expect(cuerpoTransportista({ ...formularioDe(TBA), tipo: "Propio" }).proveedorId).toBeNull();
  });

  it("rechaza vehículos sin matrícula, repetidos o con la MMA bajo la tara y conductores sin nombre, con su pestaña", () => {
    const f = { ...formularioVacio(), nombre: "Agencia" };
    const fallo = (cambio: Partial<typeof f>) => {
      try {
        cuerpoTransportista({ ...f, ...cambio });
        return null;
      } catch (e) {
        return e instanceof ErrorTransportista ? [e.pestana, e.message] : null;
      }
    };
    const v = (m: string, tara = "", mma = "") => ({ ...vehiculoVacio(), matricula: m, taraKg: tara, mmaKg: mma });
    expect(fallo({ nombre: " " })?.[0]).toBe("datos");
    expect(fallo({ vehiculos: [v(" ")] })).toEqual(["vehiculos", "Vehículo 1: indica la matrícula."]);
    expect(fallo({ vehiculos: [v("1234 BCD"), v("1234-bcd")] })?.[1]).toContain("ya está en otro vehículo");
    expect(fallo({ vehiculos: [v("1234BCD", "8000", "7000")] })?.[1]).toContain("la MMA no puede ser menor que la tara");
    expect(fallo({ vehiculos: [v("1234BCD", "7,5")] })?.[0]).toBe("vehiculos");
    expect(fallo({ conductores: [{ clave: "x", id: null, nombre: " ", documento: "", telefono: "", permiso: "", adrHasta: "", activo: true }] })?.[0]).toBe("conductores");
    expect(cuerpoTransportista({ ...f, vehiculos: [v("1234BCD", "12.000", "18.000")] }).vehiculos[0]).toMatchObject({ taraKg: 12000, mmaKg: 18000 });
  });

  it("normaliza matrículas y lleva los errores del servidor a su pestaña", () => {
    expect(normalizarMatricula(" r-5678 bbb ")).toBe("R5678BBB");
    expect(pestanaTransportista("Vehículo 2: la matrícula 1234BCD ya está en otro vehículo.")).toBe("vehiculos");
    expect(pestanaTransportista("Conductor Pepe: el DNI o NIE «12345678A» no es válido (revisa la letra).")).toBe("conductores");
    expect(pestanaTransportista("El email de tráfico «x» no es válido.")).toBe("contacto");
    expect(pestanaTransportista("El teléfono de tráfico no puede pasar de 30 caracteres.")).toBe("datos");
    expect(pestanaTransportista("Con medios propios nadie factura los portes: quita la ficha de acreedor o cambia la clase.")).toBe("datos");
  });
});

describe("Transportistas: lista y ficha", () => {
  beforeEach(() => {
    get.mockReset(); post.mockReset(); put.mockReset(); del.mockReset();
    get.mockImplementation(respuesta);
    entrarCon(["empresa.ajustes", "gasto.gestionar", "cliente.leer"]);
  });
  afterEach(() => sesion.limpiar());

  it("lista código, clase, NIF, teléfono de tráfico, acreedor, flota y uso; filtra por clase y muestra las bajas a petición", async () => {
    montar();
    const fila = (await screen.findByText("Transportes Bajo Aragón SL", { selector: "strong" })).closest("tr")!;
    expect(fila.textContent).toContain("Transporte por carretera");
    expect(fila.textContent).toContain("B44123453");
    expect(fila.textContent).toContain("978 830 100");
    expect(screen.getByText("Flota propia").closest("tr")!.textContent).toContain("Medios propios");
    expect(screen.queryByText("Seur")).toBeNull();

    fireEvent.click(screen.getByRole("button", { name: /^Medios propios/ }));
    expect(screen.getAllByRole("row").slice(1).map((r) => r.textContent)).toEqual([expect.stringContaining("Flota propia")]);
    fireEvent.click(screen.getByRole("button", { name: /^Todos/ }));

    fireEvent.click(screen.getByRole("button", { name: /Incluir bajas/ }));
    expect(screen.getByText("Seur").closest("tr")!.textContent).toContain("De baja");

    fireEvent.change(screen.getByLabelText("Buscar transportistas"), { target: { value: "r5678" } });
    expect(screen.getAllByRole("row").slice(1).map((r) => r.textContent)).toEqual([expect.stringContaining("Transportes Bajo Aragón SL")]);
  });

  it("abre la ficha con sus pestañas y guarda vehículos y conductores", async () => {
    put.mockResolvedValue(TBA);
    const ficha = await abrir("Transportes Bajo Aragón SL");
    for (const t of ["Datos", "Contacto", "Personas", "Vehículos", "Conductores", "Rutas y clientes", "Notas"]) expect(pestana(t)).toBeInTheDocument();
    expect(within(ficha).getByLabelText("Código")).toHaveValue("TBA");
    expect(within(ficha).getByLabelText("Autorización de transporte")).toHaveValue("MDP-44123");
    expect(within(ficha).getByLabelText("Factura los portes como")).toHaveValue("p1");

    fireEvent.click(pestana("Vehículos"));
    const tabla = screen.getByRole("table", { name: "Vehículos" });
    expect(within(tabla).getAllByRole("row")[2].textContent).toContain("26.500 kg");
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir vehículo" }));
    fireEvent.change(screen.getByLabelText("Matrícula del vehículo 3"), { target: { value: "9876 ccc" } });
    fireEvent.blur(screen.getByLabelText("Matrícula del vehículo 3"));
    expect(screen.getByLabelText("Matrícula del vehículo 3")).toHaveValue("9876CCC");
    fireEvent.change(screen.getByLabelText("Tara del vehículo 3"), { target: { value: "6000" } });
    fireEvent.change(screen.getByLabelText("MMA del vehículo 3"), { target: { value: "12000" } });
    fireEvent.click(screen.getByLabelText("Vehículo 3 frigorífico"));
    fireEvent.click(screen.getByLabelText("Vehículo 3 con equipo ADR"));
    fireEvent.click(screen.getByRole("button", { name: "Quitar el vehículo 1" }));

    fireEvent.click(pestana("Conductores"));
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir conductor" }));
    fireEvent.change(screen.getByLabelText("Nombre del conductor 2"), { target: { value: "Ion Popescu" } });
    fireEvent.change(screen.getByLabelText("Documento del conductor 2"), { target: { value: "X1234567L" } });
    expect(screen.getByLabelText("Certificado ADR del conductor 1")).toHaveValue("2028-05-31");
    fireEvent.change(screen.getByLabelText("Certificado ADR del conductor 2"), { target: { value: "2029-02-01" } });

    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalled());
    const [ruta, cuerpo] = put.mock.calls[0];
    expect(ruta).toBe("/transportistas/t1");
    expect(cuerpo.vehiculos).toEqual([
      expect.objectContaining({ id: "v2", matricula: "R5678BBB", equipoAdr: true }),
      { id: null, matricula: "9876CCC", tipo: "Rigido", marcaModelo: null, taraKg: 6000, mmaKg: 12000, refrigerado: true, equipoAdr: true, activo: true },
    ]);
    expect(cuerpo.conductores).toEqual([
      expect.objectContaining({ id: "c1", nombre: "Pepe Roca", adrHasta: "2028-05-31" }),
      { id: null, nombre: "Ion Popescu", documento: "X1234567L", telefono: null, permiso: null, adrHasta: "2029-02-01", activo: true },
    ]);
    expect(cuerpo).toMatchObject({ nombre: "Transportes Bajo Aragón SL", email: "trafico@tba.es", tipo: "Carretera", proveedorId: "p1" });
  });

  it("un vehículo sin matrícula no se envía y lleva a la pestaña Vehículos", async () => {
    await abrir("Transportes Bajo Aragón SL");
    fireEvent.click(pestana("Vehículos"));
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir remolque" }));
    expect(screen.getByLabelText("Clase del vehículo 3")).toHaveValue("Semirremolque");
    fireEvent.click(pestana("Datos"));
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText("Vehículo 3: indica la matrícula.")).toBeInTheDocument();
    expect(pestana("Vehículos")).toHaveAttribute("aria-selected", "true");
    expect(put).not.toHaveBeenCalled();
  });

  it("con medios propios no ofrece acreedor de portes; al pasar a agencia puede crear su ficha de acreedor transportista", async () => {
    post.mockResolvedValue({ id: "p7", codigo: "41", nombre: "Flota propia" });
    await abrir("Flota propia");
    expect(screen.queryByLabelText("Factura los portes como")).toBeNull();
    fireEvent.change(screen.getByLabelText("Clase"), { target: { value: "Agencia" } });
    expect(screen.getByLabelText("Factura los portes como")).toHaveValue("");
    fireEvent.change(screen.getByLabelText("NIF"), { target: { value: "12345678Z" } });
    fireEvent.click(screen.getByRole("button", { name: "Crear su ficha de acreedor" }));
    await waitFor(() => expect(post).toHaveBeenCalled());
    const [ruta, cuerpo] = post.mock.calls[0];
    expect(ruta).toBe("/proveedores");
    expect(cuerpo).toMatchObject({ nombre: "Flota propia", nifFiscal: "12345678Z", esAcreedor: true, tipoAcreedor: "Transportista", porcentajeIrpfDefecto: 1, claveRetencion: "G03" });
    await waitFor(() => expect(screen.getByLabelText("Factura los portes como")).toHaveValue("p7"));
  });

  it("enseña sus rutas y habituales y los traspasa a otro transportista", async () => {
    post.mockResolvedValue({ rutas: 1, clientes: 2, proveedores: 0, destinoId: "t2", destino: "Flota propia" });
    await abrir("Transportes Bajo Aragón SL");
    fireEvent.click(pestana("Rutas y clientes"));
    const rutas = await screen.findByRole("table", { name: "Rutas que cubre" });
    expect(rutas.textContent).toContain("lunes, miércoles y viernes");
    const clientes = screen.getByRole("table", { name: "Clientes que lo tienen como habitual" });
    expect(within(clientes).getByText("Conservas Calanda").closest("tr")!.textContent).toContain("De baja");
    // Solo se ofrecen como destino los de alta.
    const destino = screen.getByLabelText("Pasar todo a");
    expect(within(destino).queryByText(/Seur/)).toBeNull();
    fireEvent.change(destino, { target: { value: "t2" } });
    fireEvent.click(screen.getByRole("button", { name: "Traspasar" }));
    const dialogo = await screen.findByRole("alertdialog");
    expect(dialogo.textContent).toContain("pasarán a Flota propia");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Traspasar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/transportistas/t1/traspasar", { destinoId: "t2" }));
    expect(await screen.findByText("1 ruta, 2 clientes pasan a Flota propia.")).toBeInTheDocument();
  });

  it("alta nueva propone el siguiente código y no tiene pestaña de uso", async () => {
    montar();
    await screen.findAllByText("Transportes Bajo Aragón SL");
    fireEvent.click(screen.getByRole("button", { name: "+ Nuevo transportista" }));
    expect(await screen.findByText("Código 3")).toBeInTheDocument();
    expect(screen.queryByRole("tab", { name: /^Rutas y clientes/ })).toBeNull();
    expect(screen.getByLabelText("Clase")).toHaveValue("Carretera");
  });

  it("eliminar uno en uso ofrece darlo de baja", async () => {
    const { ApiError } = await import("../lib/api");
    del.mockRejectedValue(new ApiError("No se puede eliminar el transportista porque ya tiene rutas de reparto que cubre. Puedes darlo de baja: dejará de ofrecerse.", 409, "transportista.en_uso"));
    post.mockResolvedValue({ id: "t1", eliminado: false, activo: false });
    await abrir("Transportes Bajo Aragón SL");
    fireEvent.click(screen.getByRole("button", { name: "Eliminar" }));
    fireEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Eliminar" }));
    const enUso = await screen.findByRole("alertdialog", { name: /No se puede eliminar/ });
    expect(enUso.textContent).toContain("rutas de reparto que cubre");
    fireEvent.click(within(enUso).getByRole("button", { name: "Dar de baja" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/transportistas/t1/baja"));
  });
});
