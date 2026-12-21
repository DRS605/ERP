import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { sesion } from "../lib/sesion";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Agricultores } from "./Agricultores";
import { FichaProveedor } from "./FichaProveedor";
import { excluidoDelReagp, fueraDelTerritorioReagp, porcentajeDeClave, type Agricultor } from "../lib/agricultores";
import type { Proveedor } from "../lib/tipos";

// T7d2: agricultor completo (régimen REAGP o general, impuesto, clave H, socio, notas, bajas y la ficha de proveedor con
// la que se le compra, cuya parte fiscal se lleva desde el agricultor).

function token(permisos: string[]) {
  const carga = btoa(JSON.stringify({ sub: "u1", permiso: permisos })).replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
  return `cabecera.${carga}.firma`;
}
function entrarCon(permisos: string[]) {
  sesion.guardar({
    token: token(permisos),
    usuario: { id: "u1", email: "ana@empresa.es", nombre: "Ana" } as never,
    empresa: { id: "e1", razonSocial: "Cooperativa SCV" } as never,
  });
}

const base = {
  email: null, calle: "Camí de la Mar, 4", codigoPostal: "46470", poblacion: "Catarroja", provincia: "Valencia", pais: "ES", iban: null,
  actividadNegocioId: null, fechaAlta: "2019-03-01", fechaBajaSocio: null, observaciones: null, activo: true, fechaBaja: null,
  creadoEn: "2026-01-10T10:00:00Z", actualizadoEn: "2026-11-02T10:00:00Z", autofacturacionDesde: null,
} as const;
const JOAQUIN: Agricultor = {
  ...base, id: "a1", codigo: "1", nombre: "Joaquín Pérez Lloret", nombreComercial: "Huerta Pérez", nifFiscal: "11111111H", sujetoId: "s1",
  esSocio: true, numeroSocio: "007", regimen: "Reagp", codigoImpuesto: "REAGP12", porcentajeIrpfDefecto: 2, claveRetencion: "H01",
  proveedorId: null, proveedorCodigo: null, proveedorNombre: null, proveedorActivo: null,
};
const SAT: Agricultor = {
  ...base, id: "a2", codigo: "2", nombre: "SAT Hortícola del Turia", nombreComercial: null, nifFiscal: "V12345678", sujetoId: "s2",
  esSocio: false, numeroSocio: null, regimen: "General", codigoImpuesto: "IVA4", porcentajeIrpfDefecto: 0, claveRetencion: null,
  proveedorId: "p2", proveedorCodigo: "41", proveedorNombre: "SAT Hortícola del Turia", proveedorActivo: true,
};
const ANTIGUO: Agricultor = { ...JOAQUIN, id: "a3", codigo: "3", nombre: "Vicente Antiguo", nifFiscal: null, sujetoId: "s3", esSocio: false, numeroSocio: null, activo: false, fechaBaja: "2025-12-31T10:00:00Z" };

const TIPOS_IVA = [
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21, clase: "Ordinario", activo: true },
  { codigo: "IVA4", nombre: "IVA superreducido", porcentaje: 4, clase: "Ordinario", activo: true },
  { codigo: "REAGP12", nombre: "REAGP agrícola", porcentaje: 12, clase: "AgriculturaCompensacion", activo: true },
  { codigo: "REAGP105", nombre: "REAGP ganadería y pesca", porcentaje: 10.5, clase: "AgriculturaCompensacion", activo: true },
  { codigo: "EXPORT", nombre: "Exportación", porcentaje: 0, clase: "Exportacion", activo: true },
];

const identificacion = (nif: string, roles: unknown[]) => ({
  valido: true, mensaje: null, tipoPersona: "Fisica", tipoIdentificador: "NIF", identificador: nif, paisEmisor: "ES", sujeto: { id: "s1", nombreCompleto: "Joaquín Pérez Lloret" }, roles,
});
let rolesDelNif: unknown[] = [];

function respuesta(ruta: string) {
  if (ruta === "/agricultores") return Promise.resolve([JOAQUIN, SAT]);
  if (ruta === "/agricultores?incluirInactivos=true") return Promise.resolve([JOAQUIN, SAT, ANTIGUO]);
  if (ruta === "/agricultores/a1") return Promise.resolve(JOAQUIN);
  if (ruta === "/agricultores/a2") return Promise.resolve(SAT);
  if (ruta === "/agricultores/siguiente-codigo") return Promise.resolve({ codigo: "4" });
  if (ruta === "/tipos-iva") return Promise.resolve(TIPOS_IVA);
  if (ruta.startsWith("/sujetos/identificar")) {
    const nif = new URLSearchParams(ruta.split("?")[1]).get("nif") ?? "";
    return Promise.resolve(nif === "11111111H" ? identificacion(nif, rolesDelNif) : null);
  }
  if (ruta.startsWith("/sujetos/") && ruta.endsWith("/contactabilidad")) return Promise.resolve({ sujetoId: "s1", emails: [], contactos: [], direcciones: [], fichas: [] });
  return Promise.resolve([]);
}

const montar = () => render(<ProveedorToast><Agricultores /></ProveedorToast>);
const pestana = (nombre: string) => screen.getByRole("tab", { name: new RegExp(`^${nombre}`) });
const opciones = (etiqueta: string) => within(screen.getByLabelText(etiqueta)).getAllByRole("option").map((o) => o.textContent);

async function abrir(nombre: string) {
  montar();
  fireEvent.click((await screen.findAllByText(nombre))[0]);
  return screen.findByRole("region");
}

describe("Agricultor: reglas fiscales en la ficha", () => {
  it("sociedades, cooperativas y SAT no caben en el REAGP; tampoco fuera de la península y Baleares", () => {
    expect(excluidoDelReagp("B12345674")).toBe(true);
    expect(excluidoDelReagp("ESF12345678")).toBe(true);
    expect(excluidoDelReagp("V12345678")).toBe(true);
    expect(excluidoDelReagp("11111111H")).toBe(false);
    expect(excluidoDelReagp("X1234567L")).toBe(false);
    expect(excluidoDelReagp("")).toBe(false);
    expect(fueraDelTerritorioReagp("ES", "38001")).toBe(true);
    expect(fueraDelTerritorioReagp("ES", "52001")).toBe(true);
    expect(fueraDelTerritorioReagp("PT", "")).toBe(true);
    expect(fueraDelTerritorioReagp("ES", "07001")).toBe(false);
    expect(porcentajeDeClave("H04")).toBe(1);
    expect(porcentajeDeClave("H03")).toBe(2);
    expect(porcentajeDeClave("G01")).toBe(0);
  });
});

describe("Agricultores: lista y ficha", () => {
  beforeEach(() => {
    get.mockReset(); post.mockReset(); put.mockReset(); del.mockReset();
    get.mockImplementation(respuesta);
    rolesDelNif = [];
    entrarCon(["gasto.gestionar", "gasto.leer"]);
  });
  afterEach(() => sesion.limpiar());

  it("lista régimen e impuesto, retención con su clave y la ficha de proveedor con la que se le compra; las bajas a petición", async () => {
    montar();
    const joaquin = (await screen.findByText("Joaquín Pérez Lloret", { selector: "strong" })).closest("tr")!;
    expect(joaquin.textContent).toContain("REAGP · REAGP12");
    expect(joaquin.textContent).toContain("2% · H01");
    expect(joaquin.textContent).toContain("Socio 007");
    const sat = screen.getByText("SAT Hortícola del Turia", { selector: "strong" }).closest("tr")!;
    expect(sat.textContent).toContain("General · IVA4");
    expect(within(sat).getByText("41")).toBeInTheDocument();
    expect(screen.queryByText("Vicente Antiguo")).toBeNull();

    fireEvent.click(screen.getByRole("button", { name: /Incluir bajas/ }));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/agricultores?incluirInactivos=true"));
    expect((await screen.findByText("Vicente Antiguo", { selector: "strong" })).closest("tr")!.textContent).toContain("De baja");
  });

  it("la pestaña Fiscal ofrece los impuestos de su régimen, propone el % de la clave y guarda sin tocar el estado", async () => {
    put.mockResolvedValue(JOAQUIN);
    await abrir("Joaquín Pérez Lloret");
    for (const t of ["Datos", "Socio", "Fiscal", "Contacto", "Personas", "Direcciones", "Bancos", "Notas"]) expect(pestana(t)).toBeInTheDocument();
    fireEvent.click(pestana("Fiscal"));
    expect(screen.getByLabelText("Régimen de IVA")).toHaveValue("Reagp");
    expect(screen.getByLabelText("Compensación")).toHaveValue("REAGP12");
    expect(opciones("Compensación")).toEqual(["El de su régimen (REAGP12)", "REAGP12 · REAGP agrícola", "REAGP105 · REAGP ganadería y pesca"]);
    expect(screen.queryByLabelText("Autofacturación desde")).toBeNull();

    fireEvent.change(screen.getByLabelText("Clave de retención (190)"), { target: { value: "H04" } });
    expect(screen.getByLabelText("Retención de IRPF (%)")).toHaveValue("1");

    // En régimen general repercute IVA: la compensación ya no vale y se vuelve al propuesto.
    fireEvent.change(screen.getByLabelText("Régimen de IVA"), { target: { value: "General" } });
    expect(screen.getByLabelText("IVA de lo que vende")).toHaveValue("");
    expect(opciones("IVA de lo que vende")).toEqual(["El de su régimen (IVA4)", "IVA21 · IVA general", "IVA4 · IVA superreducido"]);
    fireEvent.change(screen.getByLabelText("Autofacturación desde"), { target: { value: "2026-01-01" } });

    fireEvent.click(pestana("Socio"));
    fireEvent.change(screen.getByLabelText("Baja como socio"), { target: { value: "2026-12-31" } });
    fireEvent.click(pestana("Notas"));
    fireEvent.change(screen.getByLabelText("Observaciones internas"), { target: { value: "Entrega en el almacén de Silla" } });

    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalled());
    const [ruta, cuerpo] = put.mock.calls[0];
    expect(ruta).toBe("/agricultores/a1");
    expect(cuerpo).toMatchObject({
      regimen: "General", codigoImpuesto: null, claveRetencion: "H04", porcentajeIrpfDefecto: 1, autofacturacionDesde: "2026-01-01",
      esSocio: true, numeroSocio: "007", fechaBajaSocio: "2026-12-31", observaciones: "Entrega en el almacén de Silla",
    });
    expect(cuerpo).not.toHaveProperty("activo");
  });

  it("un error fiscal del servidor lleva a la pestaña Fiscal", async () => {
    const { ApiError } = await import("../lib/api");
    put.mockRejectedValue(new ApiError("«IVA21» no es una compensación del REAGP: en el REAGP se le aplica REAGP12 o REAGP105.", 400, "agricultor.impuesto_regimen"));
    await abrir("Joaquín Pérez Lloret");
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText(/no es una compensación del REAGP/)).toBeInTheDocument();
    expect(pestana("Fiscal")).toHaveAttribute("aria-selected", "true");
  });

  it("en un alta el régimen sigue al NIF; una SAT en el REAGP no se envía", async () => {
    montar();
    await screen.findAllByText("Joaquín Pérez Lloret");
    fireEvent.click(screen.getByRole("button", { name: "+ Nuevo agricultor" }));
    expect(await screen.findByText("Código 4")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Nombre y apellidos o razón social"), { target: { value: "SAT Nueva" } });
    fireEvent.change(screen.getByLabelText("NIF"), { target: { value: "V12345678" } });
    fireEvent.click(pestana("Fiscal"));
    expect(screen.getByLabelText("Régimen de IVA")).toHaveValue("General");

    fireEvent.change(screen.getByLabelText("Régimen de IVA"), { target: { value: "Reagp" } });
    expect(screen.getByText(/no pueden estar en el REAGP/)).toBeInTheDocument();
    fireEvent.click(pestana("Datos"));
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(pestana("Fiscal")).toHaveAttribute("aria-selected", "true"));
    expect(post).not.toHaveBeenCalled();
  });

  it("se le compra con la ficha de proveedor de su NIF y se puede soltar", async () => {
    rolesDelNif = [
      { rol: "agricultor", id: "a1", codigo: "1", nombre: "Joaquín Pérez Lloret", nombreComercial: null, activo: true },
      { rol: "proveedor", id: "p1", codigo: "40", nombre: "Joaquín Pérez Lloret", nombreComercial: null, activo: true },
    ];
    const vinculado = { ...JOAQUIN, proveedorId: "p1", proveedorCodigo: "40", proveedorNombre: "Joaquín Pérez Lloret", proveedorActivo: true };
    post.mockResolvedValue(vinculado);
    del.mockResolvedValue(JOAQUIN);
    await abrir("Joaquín Pérez Lloret");
    fireEvent.click(pestana("Fiscal"));
    fireEvent.click(await screen.findByRole("button", { name: "Comprarle con su ficha de proveedor 40" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/agricultores/a1/proveedor", { proveedorId: "p1" }));
    expect(await screen.findByLabelText("Ficha de proveedor")).toHaveValue("40 · Joaquín Pérez Lloret");
    expect(screen.getByText(/su régimen, IVA y retención se llevan desde aquí/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Dejar de usar esta ficha" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/agricultores/a1/proveedor"));
    expect(await screen.findByRole("button", { name: "Comprarle con su ficha de proveedor 40" })).toBeInTheDocument();
  });

  it("si su NIF no tiene ficha de proveedor se la crea", async () => {
    post.mockResolvedValue({ ...JOAQUIN, proveedorId: "p9", proveedorCodigo: "52", proveedorNombre: "Huerta Pérez", proveedorActivo: true });
    await abrir("Joaquín Pérez Lloret");
    fireEvent.click(pestana("Fiscal"));
    fireEvent.click(screen.getByRole("button", { name: "Crear su ficha de proveedor" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/agricultores/a1/proveedor", {}));
    expect(await screen.findByLabelText("Ficha de proveedor")).toHaveValue("52 · Huerta Pérez");
  });

  it("con varias fichas de proveedor de su NIF pide elegir una", async () => {
    rolesDelNif = [
      { rol: "proveedor", id: "p1", codigo: "40", nombre: "Joaquín Pérez Lloret", nombreComercial: null, activo: true },
      { rol: "proveedor", id: "p5", codigo: "45", nombre: "Joaquín Pérez Lloret", nombreComercial: "Huerta Pérez", activo: false },
    ];
    post.mockResolvedValue({ ...JOAQUIN, proveedorId: "p5", proveedorCodigo: "45", proveedorNombre: "Huerta Pérez", proveedorActivo: false });
    await abrir("Joaquín Pérez Lloret");
    fireEvent.click(pestana("Fiscal"));
    const elegir = await screen.findByLabelText("Ficha de proveedor de su NIF");
    expect(opciones("Ficha de proveedor de su NIF")).toEqual(["Elige una", "40 · Joaquín Pérez Lloret", "45 · Huerta Pérez (de baja)"]);
    expect(screen.getByRole("button", { name: "Comprarle con esta ficha" })).toBeDisabled();
    fireEvent.change(elegir, { target: { value: "p5" } });
    fireEvent.click(screen.getByRole("button", { name: "Comprarle con esta ficha" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/agricultores/a1/proveedor", { proveedorId: "p5" }));
    expect(await screen.findByText("De baja", { selector: ".pill" })).toBeInTheDocument();
  });

  it("da de baja desde la ficha", async () => {
    post.mockResolvedValue({ id: "a1", eliminado: false, activo: false });
    await abrir("Joaquín Pérez Lloret");
    fireEvent.click(screen.getByRole("button", { name: "Dar de baja" }));
    const dialogo = await screen.findByRole("alertdialog");
    expect(dialogo.textContent).toContain("recibos de compensación ni liquidaciones nuevos");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Dar de baja" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/agricultores/a1/baja"));
  });

  it("con ficha de proveedor enseña sus compras: recibos en el REAGP, compras en régimen general", async () => {
    get.mockImplementation((ruta: string) => ruta.startsWith("/gastos/buscar")
      ? Promise.resolve({ elementos: [{ id: "g1", fecha: "2026-03-10", concepto: "Tomate", baseImponible: 2400, porcentajeIva: 4, cuotaIva: 96, retencionIrpf: 0, total: 2496,
        estado: "Registrado", numeroFacturaProveedor: "AF2026/000001", documentoExpedido: "Autofactura", firmadoEn: null }], total: 1 })
      : respuesta(ruta));
    await abrir("SAT Hortícola del Turia");
    fireEvent.click(pestana("Compras"));

    expect(await screen.findByText("Autofra. AF2026/000001")).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith("/gastos/buscar?proveedorId=p2&tamanoPagina=200");
    expect(screen.getByText("Sin conformidad")).toBeInTheDocument();
  });

  it("sin ficha de proveedor no hay pestaña de recibos", async () => {
    await abrir("Joaquín Pérez Lloret");
    expect(screen.getByRole("tab", { name: /^Fiscal/ })).toBeInTheDocument();
    expect(screen.queryByRole("tab", { name: /^Recibos/ })).toBeNull();
  });

  it("sin permiso para ver gastos tampoco", async () => {
    entrarCon(["gasto.gestionar"]);
    const vinculado = { ...JOAQUIN, proveedorId: "p1", proveedorCodigo: "40", proveedorNombre: "Joaquín Pérez Lloret", proveedorActivo: true };
    get.mockImplementation((ruta: string) => ruta === "/agricultores" ? Promise.resolve([vinculado, SAT])
      : ruta === "/agricultores/a1" ? Promise.resolve(vinculado) : respuesta(ruta));
    await abrir("Joaquín Pérez Lloret");
    expect(screen.getByRole("tab", { name: /^Fiscal/ })).toBeInTheDocument();
    expect(screen.queryByRole("tab", { name: /^Recibos/ })).toBeNull();
  });
});

describe("Proveedor con el que se le compra a un agricultor", () => {
  beforeEach(() => {
    get.mockReset();
    get.mockImplementation(respuesta);
    entrarCon(["gasto.gestionar"]);
  });
  afterEach(() => sesion.limpiar());

  it("su parte fiscal no se edita en la ficha del proveedor", async () => {
    const proveedor: Proveedor = {
      id: "p1", codigo: "40", nombre: "Joaquín Pérez Lloret", nifFiscal: "11111111H", email: null, poblacion: "Catarroja", provincia: "Valencia",
      porcentajeIrpfDefecto: 2, claveRetencion: "H01", activo: true, esAcreedor: false, regimenIva: "Agricultura", codigoIvaDefecto: "REAGP12",
      agricultorId: "a1", agricultorNombre: "Joaquín Pérez Lloret",
    };
    render(
      <ProveedorToast>
        <FichaProveedor proveedor={proveedor} pestana="fiscal" onCerrar={() => undefined} onGuardado={() => undefined} onCambio={() => undefined} />
      </ProveedorToast>,
    );
    expect(await screen.findByText(/se llevan en la ficha del agricultor «Joaquín Pérez Lloret»/)).toBeInTheDocument();
    expect(screen.getByLabelText("Régimen de IVA")).toBeDisabled();
    expect(screen.getByLabelText("IVA por defecto en sus gastos")).toBeDisabled();
    expect(screen.getByLabelText("Retención IRPF por defecto (%)")).toBeDisabled();
    expect(screen.getByLabelText("Clave de retención")).toBeDisabled();
    expect(screen.getByLabelText("Excluir del modelo 347")).not.toBeDisabled();
  });
});
