import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { sesion } from "../lib/sesion";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { EntidadesBancarias } from "./EntidadesBancarias";
import {
  cuerpoEntidad, describirUso, formatoCodigo, formularioEntidadDe, formularioEntidadVacio, rutaDeFicha,
  type EntidadBancaria, type UsoEntidadBancaria,
} from "../lib/entidadesBancarias";

// T7e1: maestro de entidades bancarias del grupo (lista estándar + propias, contacto, cuentas que hay en cada una).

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

const base = {
  telefono: null, email: null, web: null, notas: null, activa: true, cambiadaRespectoDeLaLista: false, nombreEstandar: null, bicEstandar: null,
  cuentas: 0, creadoEn: "2026-03-02T10:00:00Z", actualizadoEn: "2026-11-20T10:00:00Z",
};
const CAIXA: EntidadBancaria = {
  ...base, id: "b1", pais: "ES", paisNombre: "España", codigo: "2100", nombre: "CaixaBank (oficina Mérida)", bic: "CAIXESBBXXX", estandar: true,
  cambiadaRespectoDeLaLista: true, nombreEstandar: "CaixaBank", bicEstandar: "CAIXESBBXXX", cuentas: 2, telefono: "924 000 111",
};
const CAJA: EntidadBancaria = {
  ...base, id: "b2", pais: "ES", paisNombre: "España", codigo: "3001", nombre: "Caja Rural de Almendralejo", bic: "BCOEESMM001", estandar: false,
  email: "oficina@cajaalmendralejo.es", notas: "Gestor: Ana",
};
const COMMERZ: EntidadBancaria = { ...base, id: "b3", pais: "DE", paisNombre: "Alemania", codigo: "37040044", nombre: "Commerzbank Köln", bic: "COBADEFFXXX", estandar: false };
const POPULAR: EntidadBancaria = { ...base, id: "b4", pais: "ES", paisNombre: "España", codigo: "0075", nombre: "Banco Popular", bic: "POPUESMMXXX", estandar: true, activa: false };

const USO_CAIXA: UsoEntidadBancaria = {
  terceros: [
    {
      cuentaId: "c1", sujetoId: "s1", sujeto: "Olivarera del Guadiana SC", nif: "F06012348", iban: "ES91 2100 0418 4502 0005 1332", titular: null,
      predeterminadaCobros: true, predeterminadaPagos: false, activa: true,
      fichas: [
        { rol: "cliente", id: "cl1", codigo: "C10", nombre: "Olivarera del Guadiana SC", nombreComercial: null, activo: true },
        { rol: "agricultor", id: "ag1", codigo: "A3", nombre: "Olivarera del Guadiana SC", nombreComercial: null, activo: true },
      ],
    },
    {
      cuentaId: "c2", sujetoId: "s2", sujeto: "Bar La Plaza", nif: "77889900D", iban: "ES44 2100 0418 4502 0009 9999", titular: "Juan Pérez",
      predeterminadaCobros: false, predeterminadaPagos: false, activa: false, fichas: [],
    },
  ],
  propias: [{ id: "p1", alias: "Caixa principal", iban: "ES76 2100 0418 4502 0005 1332", banco: "CaixaBank", activa: true }],
};
const SIN_USO: UsoEntidadBancaria = { terceros: [], propias: [] };

function respuesta(ruta: string) {
  if (ruta === "/entidades-bancarias") return Promise.resolve([CAIXA, CAJA, COMMERZ, POPULAR]);
  if (ruta === "/entidades-bancarias/b1") return Promise.resolve(CAIXA);
  if (ruta === "/entidades-bancarias/b2") return Promise.resolve(CAJA);
  if (ruta === "/entidades-bancarias/b3") return Promise.resolve(COMMERZ);
  if (ruta === "/entidades-bancarias/b1/uso") return Promise.resolve(USO_CAIXA);
  if (ruta.endsWith("/uso")) return Promise.resolve(SIN_USO);
  return Promise.resolve([]);
}

const montar = () => render(<ProveedorToast><EntidadesBancarias /></ProveedorToast>);

async function abrir(nombre: string) {
  montar();
  fireEvent.click(await screen.findByText(nombre));
  return screen.findByRole("heading", { name: nombre });
}

describe("Entidades bancarias: lógica", () => {
  it("el cuerpo normaliza y comprueba el código con la longitud del país y el BIC de ese país", () => {
    expect(cuerpoEntidad({ ...formularioEntidadDe(CAJA), codigo: " 3001 ", bic: "bcoe esmm 001", telefono: "  " })).toEqual({
      pais: "ES", codigo: "3001", nombre: "Caja Rural de Almendralejo", bic: "BCOEESMM001", telefono: null, email: "oficina@cajaalmendralejo.es",
      web: null, notas: "Gestor: Ana", activa: true,
    });
    expect(() => cuerpoEntidad({ ...formularioEntidadVacio(), codigo: "3001" })).toThrow("necesita un nombre");
    expect(() => cuerpoEntidad({ ...formularioEntidadVacio(), nombre: "X" })).toThrow("Falta el código de la entidad: en España son 4 cifras, posiciones 5 a 8 del IBAN.");
    expect(() => cuerpoEntidad({ ...formularioEntidadVacio(), nombre: "X", codigo: "30011" })).toThrow("son 4 cifras");
    expect(() => cuerpoEntidad({ ...formularioEntidadVacio(), pais: "DE", nombre: "X", codigo: "3704" })).toThrow("8 cifras");
    expect(() => cuerpoEntidad({ ...formularioEntidadVacio(), pais: "DE", nombre: "X", codigo: "37040044", bic: "CAIXESBBXXX" }))
      .toThrow("El BIC CAIXESBBXXX es de España, no de Alemania.");
    expect(() => cuerpoEntidad({ ...formularioEntidadVacio(), nombre: "X", codigo: "3001", bic: "CAIX" })).toThrow("8 u 11 caracteres");
    // En los Países Bajos el código son letras; en un país sin tabla, opcional.
    expect(cuerpoEntidad({ ...formularioEntidadVacio(), pais: "nl", nombre: "ABN AMRO", codigo: "abna" }).codigo).toBe("ABNA");
    expect(cuerpoEntidad({ ...formularioEntidadVacio(), pais: "PL", nombre: "PKO" }).codigo).toBeNull();
    expect(() => cuerpoEntidad({ ...formularioEntidadVacio(), pais: "P", nombre: "X" })).toThrow("dos letras");
  });

  it("describe el formato del código, el uso y la ruta de cada ficha", () => {
    expect(formatoCodigo("IT")).toBe("5 cifras, posiciones 6 a 10 del IBAN");
    expect(formatoCodigo("GB")).toBe("4 letras, posiciones 5 a 8 del IBAN");
    expect(formatoCodigo("PL")).toBe("");
    expect(describirUso(2, 1)).toBe("2 cuentas de terceros y 1 cuenta de la empresa");
    expect(describirUso(1, 0)).toBe("1 cuenta de un tercero");
    expect(describirUso(0, 0)).toBe("");
    expect(rutaDeFicha("acreedor", "x")).toBe("/acreedores/x");
    expect(rutaDeFicha("comercial", "x")).toBe("");
  });
});

describe("Entidades bancarias: lista y ficha", () => {
  beforeEach(() => {
    get.mockReset(); post.mockReset(); put.mockReset(); del.mockReset();
    get.mockImplementation(respuesta);
    entrarCon(["empresa.ajustes", "cliente.leer"]);
  });
  afterEach(() => sesion.limpiar());

  it("la lista muestra país, código, BIC, origen y cuentas; las de baja, a petición", async () => {
    montar();
    const fila = (await screen.findByText("CaixaBank (oficina Mérida)")).closest("tr")!;
    expect(fila.textContent).toContain("España");
    expect(fila.textContent).toContain("2100");
    expect(fila.textContent).toContain("CAIXESBBXXX");
    expect(fila.textContent).toContain("Lista estándar");
    expect(fila.textContent).toContain("Cambiada");
    expect(within(fila).getByText("2")).toBeInTheDocument();
    expect(screen.getByText("Commerzbank Köln").closest("tr")!.textContent).toContain("Del grupo");
    expect(screen.queryByText("Banco Popular")).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: /Incluir las de baja/ }));
    expect(screen.getByText("Banco Popular").closest("tr")!.textContent).toContain("De baja");
  });

  it("una estándar no cambia de país ni de código, enseña la lista y se restablece", async () => {
    post.mockResolvedValue({ ...CAIXA, nombre: "CaixaBank", cambiadaRespectoDeLaLista: false });
    await abrir("CaixaBank (oficina Mérida)");
    expect(screen.getByLabelText("País")).toBeDisabled();
    expect(screen.getByLabelText(/^Código de entidad \(4 cifras, posiciones 5 a 8 del IBAN\)/)).toBeDisabled();
    expect(screen.getByLabelText(/^Nombre/)).not.toBeDisabled();
    expect(screen.getByRole("note").textContent).toContain("En la lista estándar: CaixaBank");
    expect(screen.queryByRole("button", { name: "Eliminar" })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Restablecer" }));
    const dialogo = await screen.findByRole("alertdialog");
    expect(dialogo.textContent).toContain("Vuelve al nombre «CaixaBank» y al BIC CAIXESBBXXX de la lista estándar.");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Restablecer" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/entidades-bancarias/b1/restablecer", {}));
    await waitFor(() => expect(screen.getByLabelText(/^Nombre/)).toHaveValue("CaixaBank"));
  });

  it("la pestaña Cuentas lista las de terceros con sus fichas y las de la empresa", async () => {
    await abrir("CaixaBank (oficina Mérida)");
    fireEvent.click(await screen.findByRole("tab", { name: "Cuentas (3)" }));
    const terceros = await screen.findByRole("table", { name: "Cuentas de terceros" });
    const olivarera = within(terceros).getByText("Olivarera del Guadiana SC").closest("tr")!;
    expect(olivarera.textContent).toContain("Cliente C10, Agricultor A3");
    expect(olivarera.textContent).toContain("Cobros");
    const bar = within(terceros).getByText(/Bar La Plaza/).closest("tr")!;
    expect(bar.textContent).toContain("Juan Pérez");
    expect(bar.textContent).toContain("De baja");
    expect(within(screen.getByRole("table", { name: "Cuentas de la empresa" })).getByText("Caixa principal")).toBeInTheDocument();
  });

  it("guarda el contacto de una entidad propia y da de alta una extranjera", async () => {
    put.mockResolvedValue({ ...CAJA, telefono: "924 670 000" });
    await abrir("Caja Rural de Almendralejo");
    fireEvent.click(screen.getByRole("tab", { name: "Contacto" }));
    expect(screen.getByLabelText("Email")).toHaveValue("oficina@cajaalmendralejo.es");
    fireEvent.change(screen.getByLabelText("Teléfono"), { target: { value: "924 670 000" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/entidades-bancarias/b2", {
      pais: "ES", codigo: "3001", nombre: "Caja Rural de Almendralejo", bic: "BCOEESMM001", telefono: "924 670 000",
      email: "oficina@cajaalmendralejo.es", web: null, notas: "Gestor: Ana", activa: true,
    }));
    expect(await screen.findByText("Entidad guardada.")).toBeInTheDocument();

    post.mockResolvedValue({ ...base, id: "b9", pais: "PL", paisNombre: "PL", codigo: null, nombre: "PKO Bank Polski", bic: "BPKOPLPW", estandar: false });
    fireEvent.click(screen.getByRole("button", { name: "+ Nueva entidad" }));
    await screen.findByRole("heading", { name: "Nueva entidad bancaria" });
    expect(screen.queryByRole("tab", { name: /^Cuentas/ })).toBeNull();
    fireEvent.change(screen.getByLabelText("País"), { target: { value: "__otro" } });
    fireEvent.change(screen.getByLabelText("Código de país (ISO)"), { target: { value: "pl" } });
    fireEvent.change(screen.getByLabelText(/^Nombre/), { target: { value: "PKO Bank Polski" } });
    fireEvent.change(screen.getByLabelText("BIC (SWIFT)"), { target: { value: "bpkoplpw" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/entidades-bancarias", expect.objectContaining({ pais: "PL", codigo: null, bic: "BPKOPLPW" })));
  });

  it("no deja guardar un código con la longitud de otro país", async () => {
    await abrir("Commerzbank Köln");
    fireEvent.change(screen.getByLabelText(/^Código de entidad/), { target: { value: "3704" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText(/En Alemania el código de la entidad son 8 cifras/)).toBeInTheDocument();
    expect(put).not.toHaveBeenCalled();
  });

  it("eliminar una con cuentas lo impide; dar de baja avisa de que deja de proponerse", async () => {
    get.mockImplementation((ruta: string) => (ruta === "/entidades-bancarias/b2/uso" ? Promise.resolve({ terceros: USO_CAIXA.terceros, propias: [] }) : respuesta(ruta)));
    put.mockResolvedValue({ ...CAJA, activa: false });
    await abrir("Caja Rural de Almendralejo");
    await screen.findByRole("tab", { name: "Cuentas (2)" });
    fireEvent.click(screen.getByRole("button", { name: "Eliminar" }));
    const bloqueo = await screen.findByRole("alertdialog");
    expect(bloqueo.textContent).toContain("Tiene 2 cuentas de terceros. Dala de baja");
    fireEvent.click(within(bloqueo).getByRole("button", { name: "Entendido" }));

    fireEvent.click(screen.getByRole("button", { name: "Dar de baja" }));
    const baja = await screen.findByRole("alertdialog");
    expect(baja.textContent).toContain("Deja de proponerse al teclear un IBAN de España con el código 3001");
    fireEvent.click(within(baja).getByRole("button", { name: "Dar de baja" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/entidades-bancarias/b2", { activa: false }));
    expect(await screen.findByRole("button", { name: "Dar de alta" })).toBeInTheDocument();
  });

  it("una propia sin cuentas se elimina", async () => {
    del.mockResolvedValue(undefined);
    await abrir("Commerzbank Köln");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/entidades-bancarias/b3/uso"));
    fireEvent.click(screen.getByRole("button", { name: "Eliminar" }));
    const dialogo = await screen.findByRole("alertdialog");
    expect(dialogo.textContent).toContain("Se elimina del todo");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Eliminar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/entidades-bancarias/b3"));
    expect(await screen.findByText("Entidad «Commerzbank Köln» eliminada.")).toBeInTheDocument();
  });

  it("sin permiso de ajustes es de solo lectura", async () => {
    entrarCon(["cliente.leer"]);
    await abrir("Caja Rural de Almendralejo");
    expect(screen.queryByRole("button", { name: "Guardar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Eliminar" })).toBeNull();
  });
});
