import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { sesion } from "../lib/sesion";

const { get, post, put, del, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));

import { CartasPorte } from "./CartasPorte";
import {
  cuerpoCarta, domicilio, ErrorCarta, formularioDe, formularioVacio, leerNumero, mercanciaVacia, pestanaCarta,
  type CartaPorte, type CartaPorteResumen, type FormularioCarta,
} from "../lib/cartasPorte";
import type { Transportista } from "../lib/transportistas";

// T7c2b: carta de porte como documento de control, con transportista, vehículo, remolque y conductor de su ficha.

function token(permisos: string[]) {
  const carga = btoa(JSON.stringify({ sub: "u1", permiso: permisos })).replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
  return `cabecera.${carga}.firma`;
}

const TBA: Transportista = {
  id: "t1", codigo: "TBA", nombre: "Transportes Bajo Aragón SL", nifFiscal: "B44123453", sujetoId: "st", tipo: "Carretera",
  telefono: null, email: null, calle: "Pol. Ind. La Estación, nave 4", codigoPostal: "44600", poblacion: "Alcañiz", provincia: "Teruel", pais: "ES",
  autorizacion: "MDPE-123456", proveedorId: null, proveedor: null, observaciones: null, activo: true, fechaBaja: null,
  creadoEn: "2026-01-10T10:00:00Z", actualizadoEn: "2026-11-02T10:00:00Z",
  vehiculos: [
    { id: "v1", matricula: "4521KBD", tipo: "Tractora", marcaModelo: "Volvo FH 500", taraKg: null, mmaKg: null, cargaUtilKg: null, refrigerado: false, activo: true },
    { id: "v2", matricula: "R1837BCF", tipo: "Semirremolque", marcaModelo: "Schmitz SKO", taraKg: null, mmaKg: null, cargaUtilKg: null, refrigerado: true, activo: true },
    { id: "v3", matricula: "1111AAA", tipo: "Rigido", marcaModelo: null, taraKg: null, mmaKg: null, cargaUtilKg: null, refrigerado: false, activo: false },
  ],
  conductores: [
    { id: "c1", nombre: "Javier Lahoz", documento: "12345678Z", telefono: null, permiso: null, activo: true },
    { id: "c2", nombre: "Pedro Antiguo", documento: "X1234567L", telefono: null, permiso: null, activo: false },
  ],
  rutas: 0, clientes: 1, proveedores: 0,
};

const CLIENTE = {
  id: "k1", codigo: "10", nombre: "Mercados del Sur SL", nifFiscal: "B12345674", calle: "C/ Asunción 20", codigoPostal: "41011", poblacion: "Sevilla",
  provincia: "Sevilla", pais: "ES", sujetoId: "s1", transportistaHabitualId: "t1", portes: "Debidos", activo: true,
};

const EMPRESA = { razonSocial: "Frutas Map SL", nif: "B46000001", calle: "Av. del Puerto 10", codigoPostal: "46021", poblacion: "Valencia", provincia: "Valencia", pais: "ES" };

const CARTA: CartaPorte = {
  id: "cp1", numeroCompleto: "CP2026/00001", serie: null, fechaExpedicion: "2026-12-21", estado: "Emitida", motivoAnulacion: null, anuladaEn: null,
  remitenteNombre: "Frutas Map SL", remitenteNif: "B46000001", remitenteDomicilio: "Av. del Puerto 10, 46021 Valencia",
  destinatarioClienteId: "k1", destinatarioNombre: "Mercados del Sur SL", destinatarioNif: "B12345674", destinatarioDomicilio: "C/ Asunción 20, 41011 Sevilla",
  modalidad: "Carretera", transportistaId: "t1", transportistaNombre: "Transportes Bajo Aragón SL", transportistaNif: "B44123453",
  transportistaDomicilio: "Pol. Ind. La Estación, nave 4, 44600 Alcañiz (Teruel)", transportistaAutorizacion: "MDPE-123456",
  matricula: "4521KBD", vehiculoDescripcion: "Cabeza tractora · Volvo FH 500", requiereRemolque: true, matriculaRemolque: "R1837BCF",
  remolqueDescripcion: "Semirremolque · Schmitz SKO · frigorífico", conductorNombre: "Javier Lahoz", conductorDocumento: "12345678Z",
  lugarOrigen: "Av. del Puerto 10, 46021 Valencia", lugarDestino: "Ctra. de la Isla s/n, 41014 Sevilla", fechaCarga: "2026-12-21", fechaEntrega: "2026-12-22",
  portes: "Debidos", temperatura: "0 a 4 °C", observaciones: null, albaranId: null, totalBultos: 30, totalPesoKg: 20600.5, datosPendientes: [],
  creadoEn: "2026-12-21T08:00:00Z", actualizadoEn: "2026-12-21T08:00:00Z",
  lineas: [
    { descripcion: "Naranja Navel calibre 3", bultos: 26, pesoKg: 18200, lote: "L-2612", embalaje: "Palé" },
    { descripcion: "Limón Verna", bultos: 4, pesoKg: 2400.5, lote: null, embalaje: "Palé" },
  ],
};

const resumen = (c: CartaPorte, cambio: Partial<CartaPorteResumen> = {}): CartaPorteResumen => ({ ...c, datosPendientes: c.datosPendientes.length, ...cambio });
const LISTA: CartaPorteResumen[] = [
  resumen(CARTA),
  resumen(CARTA, {
    id: "cp2", numeroCompleto: "CP2026/00002", destinatarioNombre: "Frutería Paqui", lugarDestino: "Calle Mayor 3, Teruel", transportistaNombre: "Agencia Exprés",
    matricula: null, matriculaRemolque: null, datosPendientes: 2,
  }),
  resumen(CARTA, { id: "cp3", numeroCompleto: "CP2026/00003", estado: "Anulada", destinatarioNombre: "Hiper Levante" }),
];

function respuesta(ruta: string) {
  if (ruta === "/cartas-porte") return Promise.resolve(LISTA);
  if (ruta === "/cartas-porte/cp1") return Promise.resolve(CARTA);
  if (ruta === "/clientes") return Promise.resolve([CLIENTE]);
  if (ruta === "/transportistas") return Promise.resolve([TBA]);
  if (ruta === "/empresas/actual") return Promise.resolve(EMPRESA);
  if (ruta === "/sujetos/s1/direcciones")
    return Promise.resolve([
      { uso: "Facturacion", calle: "Apartado 7", codigoPostal: "41080", poblacion: "Sevilla", provincia: "Sevilla", pais: "ES", predeterminada: true },
      { uso: "Envio", calle: "Ctra. de la Isla s/n", codigoPostal: "41014", poblacion: "Sevilla", provincia: "Sevilla", pais: "ES", predeterminada: true },
    ]);
  return Promise.resolve([]);
}

const montar = () => render(<ProveedorToast><CartasPorte /></ProveedorToast>);
const pestana = (nombre: string) => screen.getByRole("tab", { name: new RegExp(`^${nombre}`) });
const campo = (id: string) => document.getElementById(id) as HTMLInputElement | HTMLSelectElement;

async function abrirCarta() {
  montar();
  fireEvent.click((await screen.findAllByText("CP2026/00001"))[0]);
  await screen.findByRole("tab", { name: /^Transporte/ });
}

describe("Carta de porte: lógica de la ficha", () => {
  const conMercancia = (f: FormularioCarta): FormularioCarta => ({ ...f, lineas: [{ ...mercanciaVacia(), descripcion: "Naranja", bultos: "26", pesoKg: "18.200,5" }] });

  it("lo elegido de un maestro va por id y sin sus textos; lo escrito, como texto", () => {
    const deMaestro = cuerpoCarta({ ...formularioDe(CARTA), vehiculoId: "v1", remolqueId: "v2", conductorId: "c1" });
    expect(deMaestro).toMatchObject({
      destinatarioClienteId: "k1", destinatarioNombre: null, destinatarioNif: null, destinatarioDomicilio: null,
      transportistaId: "t1", transportistaNombre: null, transportistaNif: null, transportistaAutorizacion: null,
      vehiculoId: "v1", matricula: null, remolqueId: "v2", matriculaRemolque: null, conductorId: "c1", conductorNombre: null, conductorDocumento: null,
      portes: "Debidos", temperatura: "0 a 4 °C", fechaCarga: "2026-12-21", fechaEntrega: "2026-12-22",
    });
    expect(deMaestro.lineas).toEqual([
      { descripcion: "Naranja Navel calibre 3", lote: "L-2612", embalaje: "Palé", bultos: 26, pesoKg: 18200 },
      { descripcion: "Limón Verna", lote: null, embalaje: "Palé", bultos: 4, pesoKg: 2400.5 },
    ]);

    const escrito = cuerpoCarta(conMercancia({
      ...formularioVacio("2026-12-21"), destinatarioNombre: " Frutería Paqui ", destinatarioNif: "12345678Z", modalidad: "Agencia",
      transportistaNombre: "Agencia Exprés", transportistaNif: "B12345674", matricula: "1234 bcd", conductorNombre: "Ana", conductorDocumento: "X1234567L",
    }));
    expect(escrito).toMatchObject({
      destinatarioClienteId: null, destinatarioNombre: "Frutería Paqui", destinatarioNif: "12345678Z", modalidad: "Agencia", transportistaId: null,
      transportistaNombre: "Agencia Exprés", transportistaNif: "B12345674", vehiculoId: null, matricula: "1234 bcd", conductorNombre: "Ana",
    });
    expect(escrito.lineas).toEqual([{ descripcion: "Naranja", lote: null, embalaje: null, bultos: 26, pesoKg: 18200.5 }]);
  });

  it("rechaza lo que falta con la pestaña que hay que corregir", () => {
    const fallo = (f: FormularioCarta) => {
      try {
        cuerpoCarta(f);
        return null;
      } catch (e) {
        return e instanceof ErrorCarta ? [e.pestana, e.message] : null;
      }
    };
    const base = conMercancia({ ...formularioVacio("2026-12-21"), destinatarioNombre: "X" });
    expect(fallo({ ...base, destinatarioNombre: " " })?.[0]).toBe("datos");
    expect(fallo({ ...base, fechaCarga: "2026-12-21", fechaEntrega: "2026-12-20" })).toEqual(["datos", "La entrega no puede ser anterior a la carga."]);
    expect(fallo({ ...base, lineas: [mercanciaVacia()] })?.[0]).toBe("mercancias");
    expect(fallo({ ...base, lineas: [{ ...base.lineas[0], bultos: "2,5" }] })?.[1]).toContain("número entero");
    expect(fallo({ ...base, lineas: [{ ...base.lineas[0], pesoKg: "mucho" }] })?.[1]).toContain("peso no es un número");
    expect(fallo({ ...base, lineas: [base.lineas[0], { ...mercanciaVacia(), bultos: "3" }] })).toEqual(["mercancias", "Mercancía 2: escribe qué es."]);
  });

  it("lee números a la española, compone domicilios como la carta y lleva los errores del servidor a su pestaña", () => {
    expect(leerNumero("1.234,5")).toBe(1234.5);
    expect(leerNumero("1234,5")).toBe(1234.5);
    expect(leerNumero("12.000")).toBe(12000);
    expect(leerNumero("250.5")).toBe(250.5);
    expect(leerNumero(" ")).toBe(0);
    expect(leerNumero("abc")).toBeNaN();

    expect(domicilio(EMPRESA)).toBe("Av. del Puerto 10, 46021 Valencia");
    expect(domicilio(TBA)).toBe("Pol. Ind. La Estación, nave 4, 44600 Alcañiz (Teruel)");
    expect(domicilio({ calle: "Rue de Rivoli 1", codigoPostal: "75001", poblacion: "Paris", pais: "fr" })).toBe("Rue de Rivoli 1, 75001 Paris, FR");
    expect(domicilio({})).toBe("");

    expect(pestanaCarta("El vehículo 1111AAA está fuera de uso.")).toBe("transporte");
    expect(pestanaCarta("El DNI o NIE del conductor no es válido.")).toBe("transporte");
    expect(pestanaCarta("Mercancía 1: el peso no puede pasar de 60.000 kg.")).toBe("mercancias");
    expect(pestanaCarta("Las observaciones no pueden pasar de 1000 caracteres.")).toBe("notas");
    expect(pestanaCarta("La fecha de expedición es de un ejercicio cerrado.")).toBe("datos");
  });
});

describe("Cartas de porte: lista y ficha", () => {
  beforeEach(() => {
    get.mockReset(); post.mockReset(); put.mockReset(); del.mockReset(); archivo.mockReset();
    get.mockImplementation(respuesta);
    sesion.guardar({
      token: token(["factura.crear", "factura.leer", "cliente.leer"]),
      usuario: { id: "u1", email: "ana@empresa.es", nombre: "Ana" } as never,
      empresa: { id: "e1", razonSocial: "Frutas Map SL" } as never,
    });
  });
  afterEach(() => sesion.limpiar());

  it("lista destinatario, transportista, matrículas, totales y si el documento de control está completo; filtra y busca", async () => {
    montar();
    const fila = (await screen.findByText("CP2026/00001")).closest("tr")!;
    expect(fila.textContent).toContain("Mercados del Sur SL");
    expect(fila.textContent).toContain("Transportes Bajo Aragón SL");
    expect(fila.textContent).toContain("4521KBD / R1837BCF");
    expect(fila.textContent).toContain("Completo");
    expect(screen.getByText("CP2026/00002").closest("tr")!.textContent).toContain("Faltan 2");
    expect(screen.getByText("CP2026/00003").closest("tr")!.textContent).toContain("Anulada");

    fireEvent.click(screen.getByRole("button", { name: /^Con datos pendientes/ }));
    expect(screen.getAllByRole("row").slice(1).map((r) => r.textContent)).toEqual([expect.stringContaining("CP2026/00002"), expect.stringContaining("Totales")]);
    fireEvent.click(screen.getByRole("button", { name: /^Anuladas/ }));
    expect(screen.getByText("CP2026/00003")).toBeInTheDocument();
    expect(screen.queryByText("CP2026/00001")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: /^Todas/ }));

    fireEvent.change(screen.getByLabelText("Buscar cartas de porte"), { target: { value: "paqui" } });
    expect(screen.getByText("CP2026/00002")).toBeInTheDocument();
    expect(screen.queryByText("CP2026/00001")).toBeNull();
  });

  it("una carta nueva toma del cliente el destino de envío, los portes y su transportista habitual con su vehículo, remolque y conductor", async () => {
    post.mockResolvedValue({ ...CARTA, id: "cp9", numeroCompleto: "CP2026/00009" });
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nueva carta de porte" }));
    await waitFor(() => expect(campo("cp_origen")).toHaveValue("Av. del Puerto 10, 46021 Valencia"));
    expect(campo("cp_rem_nombre")).toHaveValue("Frutas Map SL");
    expect(campo("cp_rem_nif")).toHaveValue("B46000001");

    await waitFor(() => expect(screen.getByRole("option", { name: "10 · Mercados del Sur SL" })).toBeInTheDocument());
    fireEvent.change(campo("cp_cliente"), { target: { value: "k1" } });
    await waitFor(() => expect(campo("cp_destino")).toHaveValue("Ctra. de la Isla s/n, 41014 Sevilla"));
    expect(campo("cp_dest_nif")).toHaveValue("B12345674");
    expect(campo("cp_dest_dom")).toHaveValue("C/ Asunción 20, 41011 Sevilla");
    expect(campo("cp_portes")).toHaveValue("Debidos");

    fireEvent.click(pestana("Transporte"));
    expect(campo("cp_transp")).toHaveValue("t1");
    expect(campo("cp_tr_aut")).toHaveValue("MDPE-123456");
    expect(campo("cp_modalidad")).toHaveValue("Transporte por carretera");
    // Solo tiene una tractora en uso: va puesta con su semirremolque y su único conductor en activo.
    expect(campo("cp_vehiculo")).toHaveValue("v1");
    expect(within(campo("cp_vehiculo")).queryByText(/1111AAA/)).toBeNull();
    expect(campo("cp_remolque")).toHaveValue("v2");
    expect(campo("cp_conductor")).toHaveValue("c1");
    expect(campo("cp_cond_doc")).toHaveValue("12345678Z");
    expect(campo("cp_desc")).toHaveValue("4521KBD: Cabeza tractora · Volvo FH 500   ·   R1837BCF: Semirremolque · Schmitz SKO · frigorífico");

    // Sin semirremolque, avisa de que el documento de control lo pide.
    fireEvent.change(campo("cp_remolque"), { target: { value: "" } });
    expect(screen.getByText(/lleva también la matrícula del semirremolque/)).toBeInTheDocument();
    fireEvent.change(campo("cp_remolque"), { target: { value: "v2" } });
    fireEvent.change(campo("cp_temp"), { target: { value: "0 a 4 °C" } });

    fireEvent.click(pestana("Mercancías"));
    fireEvent.change(screen.getByLabelText("Mercancía 1"), { target: { value: "Naranja Navel calibre 3" } });
    fireEvent.change(screen.getByLabelText("Lote de la mercancía 1"), { target: { value: "L-2612" } });
    fireEvent.change(screen.getByLabelText("Bultos de la mercancía 1"), { target: { value: "26" } });
    fireEvent.change(screen.getByLabelText("Peso de la mercancía 1"), { target: { value: "18.200,5" } });
    expect(screen.getByRole("table", { name: "Mercancías" }).querySelector("tfoot")!.textContent).toContain("18.200,5");

    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(post).toHaveBeenCalled());
    const [ruta, cuerpo] = post.mock.calls[0];
    expect(ruta).toBe("/cartas-porte");
    expect(cuerpo).toMatchObject({
      destinatarioClienteId: "k1", destinatarioNombre: null, lugarOrigen: "Av. del Puerto 10, 46021 Valencia", lugarDestino: "Ctra. de la Isla s/n, 41014 Sevilla",
      portes: "Debidos", modalidad: "Carretera", transportistaId: "t1", transportistaNombre: null, vehiculoId: "v1", matricula: null, remolqueId: "v2",
      conductorId: "c1", temperatura: "0 a 4 °C",
    });
    expect(cuerpo.lineas).toEqual([{ descripcion: "Naranja Navel calibre 3", lote: "L-2612", embalaje: null, bultos: 26, pesoKg: 18200.5 }]);
    expect(await screen.findByText("Carta de porte CP2026/00009 creada.")).toBeInTheDocument();
  });

  it("sin mercancías no se envía y lleva a la pestaña Mercancías", async () => {
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nueva carta de porte" }));
    fireEvent.change(campo("cp_dest_nombre"), { target: { value: "Frutería Paqui" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText("Añade al menos una mercancía con su descripción.")).toBeInTheDocument();
    expect(pestana("Mercancías")).toHaveAttribute("aria-selected", "true");
    expect(post).not.toHaveBeenCalled();
  });

  it("abre una carta con la flota del transportista, cambia el conductor por uno escrito y guarda", async () => {
    put.mockResolvedValue({ ...CARTA, conductorNombre: "Ion Popescu", conductorDocumento: "X1234567L", datosPendientes: [] });
    await abrirCarta();
    expect(screen.getByText("Documento de control completo")).toBeInTheDocument();
    expect(pestana("Mercancías \\(2\\)")).toBeInTheDocument();
    expect(campo("cp_dest_nif")).toHaveAttribute("readonly");

    fireEvent.click(pestana("Transporte"));
    await waitFor(() => expect(campo("cp_vehiculo")).toHaveValue("v1"));
    expect(campo("cp_remolque")).toHaveValue("v2");
    expect(campo("cp_conductor")).toHaveValue("c1");

    fireEvent.change(campo("cp_conductor"), { target: { value: "__otro" } });
    fireEvent.change(campo("cp_cond_nombre"), { target: { value: "Ion Popescu" } });
    fireEvent.change(campo("cp_cond_doc"), { target: { value: "X1234567L" } });

    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalled());
    const [ruta, cuerpo] = put.mock.calls[0];
    expect(ruta).toBe("/cartas-porte/cp1");
    expect(cuerpo).toMatchObject({
      transportistaId: "t1", vehiculoId: "v1", remolqueId: "v2", conductorId: null, conductorNombre: "Ion Popescu", conductorDocumento: "X1234567L",
    });
    expect(cuerpo.lineas).toHaveLength(2);
    expect(await screen.findByText("Carta de porte CP2026/00001 guardada.")).toBeInTheDocument();
  });

  it("un error del servidor lleva a su pestaña", async () => {
    put.mockRejectedValue(new Error("El vehículo 1111AAA está fuera de uso."));
    await abrirCarta();
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText("El vehículo 1111AAA está fuera de uso.")).toBeInTheDocument();
    expect(pestana("Transporte")).toHaveAttribute("aria-selected", "true");
  });

  it("imprime con la sesión y se anula con motivo; anulada queda de solo lectura", async () => {
    archivo.mockResolvedValue(new Blob(["%PDF"], { type: "application/pdf" }));
    const crear = vi.fn(() => "blob:carta");
    const soltar = vi.fn();
    Object.assign(URL, { createObjectURL: crear, revokeObjectURL: soltar });
    post.mockResolvedValue({ ...CARTA, estado: "Anulada", motivoAnulacion: "Viaje cancelado por el cliente", anuladaEn: "2026-12-21T12:00:00Z" });
    await abrirCarta();

    fireEvent.click(screen.getByRole("button", { name: "Imprimir" }));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/cartas-porte/cp1/pdf"));
    expect(crear).toHaveBeenCalled();

    fireEvent.click(screen.getByRole("button", { name: "Anular" }));
    const dialogo = screen.getByRole("alertdialog");
    fireEvent.change(within(dialogo).getByLabelText("Motivo"), { target: { value: "Viaje cancelado por el cliente" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Anular" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/cartas-porte/cp1/anular", { motivo: "Viaje cancelado por el cliente" }));

    expect(await screen.findByText(/Anulada el .*: Viaje cancelado por el cliente/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Guardar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Anular" })).toBeNull();
    expect(screen.getByRole("button", { name: "Cerrar" })).toBeInTheDocument();
    expect(campo("cp_origen")).toBeDisabled();
  });
});
