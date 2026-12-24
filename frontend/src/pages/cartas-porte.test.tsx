import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { sesion } from "../lib/sesion";

const { get, post, put, del, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));

import { CartasPorte } from "./CartasPorte";
import {
  adrVacio, conSusEnvios, consultaDocumentos, cuerpoCarta, documentosDe, documentosDeConsulta, domicilio, enviosParaAnadir, ErrorCarta, formularioDe, formularioVacio, leerNumero,
  mercanciaVacia, pestanaCarta, resumenAdr, rutaCartaDeAlbaranes,
  type CartaPorte, type CartaPorteResumen, type EntregaSinCarta, type EnvioCarta, type FormularioCarta, type FormularioEnvio, type PropuestaCarta,
} from "../lib/cartasPorte";
import type { Transportista } from "../lib/transportistas";
import { ApiError } from "../lib/api";
import { enlaceWhatsApp, versionesDeca, type Deca } from "../lib/deca";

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
    { id: "v1", matricula: "4521KBD", tipo: "Tractora", marcaModelo: "Volvo FH 500", taraKg: null, mmaKg: null, cargaUtilKg: null, refrigerado: false, equipoAdr: false, activo: true },
    { id: "v2", matricula: "R1837BCF", tipo: "Semirremolque", marcaModelo: "Schmitz SKO", taraKg: null, mmaKg: null, cargaUtilKg: null, refrigerado: true, equipoAdr: false, activo: true },
    { id: "v3", matricula: "1111AAA", tipo: "Rigido", marcaModelo: null, taraKg: null, mmaKg: null, cargaUtilKg: null, refrigerado: false, equipoAdr: false, activo: false },
  ],
  conductores: [
    { id: "c1", nombre: "Javier Lahoz", documento: "12345678Z", telefono: null, permiso: null, adrHasta: null, activo: true },
    { id: "c2", nombre: "Pedro Antiguo", documento: "X1234567L", telefono: null, permiso: null, adrHasta: null, activo: false },
  ],
  rutas: 0, clientes: 1, proveedores: 0,
};

const CLIENTE = {
  id: "k1", codigo: "10", nombre: "Mercados del Sur SL", nifFiscal: "B12345674", calle: "C/ Asunción 20", codigoPostal: "41011", poblacion: "Sevilla",
  provincia: "Sevilla", pais: "ES", sujetoId: "s1", transportistaHabitualId: "t1", portes: "Debidos", activo: true,
};

const EMPRESA = { razonSocial: "Frutas Map SL", nif: "B46000001", calle: "Av. del Puerto 10", codigoPostal: "46021", poblacion: "Valencia", provincia: "Valencia", pais: "ES" };

const SIN_ARTICULO = { productoId: null, cantidad: null, unidad: null, volumenM3: null, adr: null };

const ENVIO: EnvioCarta = {
  albaranId: null, albaranNumero: null, facturaId: null, facturaNumero: null, referencia: null,
  destinatarioClienteId: "k1", destinatarioNombre: "Mercados del Sur SL", destinatarioNif: "B12345674", destinatarioDomicilio: "C/ Asunción 20, 41011 Sevilla",
  lugarOrigen: null, lugarDestino: "Ctra. de la Isla s/n, 41014 Sevilla", fechaEntrega: null, portes: null, totalBultos: 30, totalPesoKg: 20600.5, totalVolumenM3: null,
  lineas: [
    { descripcion: "Naranja Navel calibre 3", bultos: 26, pesoKg: 18200, lote: "L-2612", embalaje: "Palé", ...SIN_ARTICULO },
    { descripcion: "Limón Verna", bultos: 4, pesoKg: 2400.5, lote: null, embalaje: "Palé", ...SIN_ARTICULO },
  ],
};

const CARTA: CartaPorte = {
  id: "cp1", numeroCompleto: "CP2026/00001", serie: null, fechaExpedicion: "2026-12-21", estado: "Emitida", motivoAnulacion: null, anuladaEn: null,
  remitenteNombre: "Frutas Map SL", remitenteNif: "B46000001", remitenteDomicilio: "Av. del Puerto 10, 46021 Valencia",
  modalidad: "Carretera", transportistaId: "t1", transportistaNombre: "Transportes Bajo Aragón SL", transportistaNif: "B44123453",
  transportistaDomicilio: "Pol. Ind. La Estación, nave 4, 44600 Alcañiz (Teruel)", transportistaAutorizacion: "MDPE-123456",
  matricula: "4521KBD", vehiculoDescripcion: "Cabeza tractora · Volvo FH 500", requiereRemolque: true, matriculaRemolque: "R1837BCF",
  remolqueDescripcion: "Semirremolque · Schmitz SKO · frigorífico", conductorNombre: "Javier Lahoz", conductorDocumento: "12345678Z", conductorAdrHasta: null,
  lugarOrigen: "Av. del Puerto 10, 46021 Valencia", fechaCarga: "2026-12-21", fechaEntrega: "2026-12-22",
  portes: "Debidos", temperatura: "0 a 4 °C", observaciones: null, autorizacionEspecial: null, exencionDeca: "Ninguna", estadoDeca: "NoNecesita", deca: null, totalBultos: 30, totalPesoKg: 20600.5, totalVolumenM3: null, adr: null, datosPendientes: [],
  creadoEn: "2026-12-21T08:00:00Z", actualizadoEn: "2026-12-21T08:00:00Z",
  envios: [ENVIO],
};

const resumen = (c: CartaPorte, cambio: Partial<CartaPorteResumen> = {}): CartaPorteResumen => ({
  ...c, datosPendientes: c.datosPendientes.length, llevaAdr: c.adr !== null, destinatarios: c.envios.map((e) => e.destinatarioNombre), destinos: c.envios.map((e) => e.lugarDestino),
  documentos: [], envios: c.envios.length, ...cambio,
});
const LISTA: CartaPorteResumen[] = [
  resumen(CARTA),
  resumen(CARTA, {
    id: "cp2", numeroCompleto: "CP2026/00002", destinatarios: ["Frutería Paqui", "Bar La Plaza"], destinos: ["Calle Mayor 3, Teruel", "Pl. Mayor 1, Teruel"], documentos: ["AV2026/00031", "FV2026/00012"], envios: 2, transportistaNombre: "Agencia Exprés",
    matricula: null, matriculaRemolque: null, datosPendientes: 2,
  }),
  resumen(CARTA, { id: "cp3", numeroCompleto: "CP2026/00003", estado: "Anulada", destinatarios: ["Hiper Levante"] }),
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
  const NARANJA = { ...mercanciaVacia(), descripcion: "Naranja", bultos: "26", pesoKg: "18.200,5" };
  /** La carta con su único envío cambiado. */
  const con = (f: FormularioCarta, cambio: Partial<FormularioEnvio>): FormularioCarta => ({ ...f, envios: [{ ...f.envios[0], ...cambio }] });

  it("lo elegido de un maestro va por id y sin sus textos; lo escrito, como texto", () => {
    const deMaestro = cuerpoCarta({ ...formularioDe(CARTA), vehiculoId: "v1", remolqueId: "v2", conductorId: "c1" });
    expect(deMaestro.envios).toMatchObject([{ destinatarioClienteId: "k1", destinatarioNombre: null, destinatarioNif: null, destinatarioDomicilio: null }]);
    expect(deMaestro).toMatchObject({
      transportistaId: "t1", transportistaNombre: null, transportistaNif: null, transportistaAutorizacion: null,
      vehiculoId: "v1", matricula: null, remolqueId: "v2", matriculaRemolque: null, conductorId: "c1", conductorNombre: null, conductorDocumento: null,
      portes: "Debidos", temperatura: "0 a 4 °C", fechaCarga: "2026-12-21", fechaEntrega: "2026-12-22",
    });
    expect(deMaestro.envios[0].lineas).toEqual([
      { descripcion: "Naranja Navel calibre 3", lote: "L-2612", embalaje: "Palé", bultos: 26, pesoKg: 18200, ...SIN_ARTICULO },
      { descripcion: "Limón Verna", lote: null, embalaje: "Palé", bultos: 4, pesoKg: 2400.5, ...SIN_ARTICULO },
    ]);

    const escrito = cuerpoCarta(con({
      ...formularioVacio("2026-12-21"), modalidad: "Agencia",
      transportistaNombre: "Agencia Exprés", transportistaNif: "B12345674", matricula: "1234 bcd", conductorNombre: "Ana", conductorDocumento: "X1234567L",
    }, { destinatarioNombre: " Frutería Paqui ", destinatarioNif: "12345678Z", referencia: " PO-88 ", lineas: [NARANJA] }));
    expect(escrito.envios).toMatchObject([{ destinatarioClienteId: null, destinatarioNombre: "Frutería Paqui", destinatarioNif: "12345678Z", referencia: "PO-88", lugarOrigen: null, portes: null }]);
    expect(escrito).toMatchObject({
      modalidad: "Agencia", transportistaId: null,
      transportistaNombre: "Agencia Exprés", transportistaNif: "B12345674", vehiculoId: null, matricula: "1234 bcd", conductorNombre: "Ana",
    });
    expect(escrito.envios[0].lineas).toEqual([{ descripcion: "Naranja", lote: null, embalaje: null, bultos: 26, pesoKg: 18200.5, ...SIN_ARTICULO }]);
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
    const base = con(formularioVacio("2026-12-21"), { destinatarioNombre: "X", lineas: [NARANJA] });
    expect(fallo(con(base, { destinatarioNombre: " " }))).toEqual(["datos", "Indica el destinatario: selecciona un cliente o escribe su nombre."]);
    expect(fallo({ ...base, fechaCarga: "2026-12-21", fechaEntrega: "2026-12-20" })).toEqual(["datos", "La entrega no puede ser anterior a la carga."]);
    expect(fallo(con(base, { lineas: [mercanciaVacia()] }))).toEqual(["mercancias", "Añade al menos una mercancía con su descripción."]);
    expect(fallo(con(base, { lineas: [{ ...NARANJA, bultos: "2,5" }] }))?.[1]).toContain("número entero");
    expect(fallo(con(base, { lineas: [{ ...NARANJA, pesoKg: "mucho" }] }))?.[1]).toContain("peso no es un número");
    expect(fallo(con(base, { lineas: [NARANJA, { ...mercanciaVacia(), bultos: "3" }] }))).toEqual(["mercancias", "Mercancía 2: indica la descripción."]);

    // Con varios, cada error dice de cuál es y lleva a los envíos.
    const dos = (cambio: Partial<FormularioEnvio>): FormularioCarta => ({ ...base, fechaCarga: "2026-12-21", envios: [...base.envios, { ...base.envios[0], clave: "e2", ...cambio }] });
    expect(fallo(dos({}))).toBeNull();
    expect(fallo(dos({ destinatarioNombre: "" }))).toEqual(["mercancias", "Envío 2: indica el destinatario: selecciona un cliente o escribe su nombre."]);
    expect(fallo(dos({ fechaEntrega: "2026-12-20" }))).toEqual(["mercancias", "Envío 2: la entrega no puede ser anterior a la carga."]);
    expect(fallo(dos({ lineas: [] }))).toEqual(["mercancias", "Envío 2: añade al menos una mercancía con su descripción."]);
    expect(fallo(dos({ lineas: [NARANJA, { ...NARANJA, pesoKg: "mucho" }] }))).toEqual(["mercancias", "Envío 2, mercancía 2: el peso no es un número válido."]);
  });

  it("lo que se añade de otra carta escribe solo lo que no es como en esta, y si se queda un envío es de la carta", () => {
    const f = formularioDe(CARTA);
    const otra: CartaPorte = {
      ...CARTA, lugarOrigen: "Almacén de Alcañiz", fechaEntrega: "2026-12-22", portes: "NoAplica",
      envios: [{ ...ENVIO, albaranId: "a2" }, { ...ENVIO, facturaId: "f1", lugarOrigen: "Av. del Puerto 10, 46021 Valencia", fechaEntrega: "2026-12-23", portes: "Pagados" }],
    };
    const anadidos = enviosParaAnadir(otra, f);
    expect(anadidos.map((e) => [e.albaranId || e.facturaId, e.lugarOrigen, e.fechaEntrega, e.portes])).toEqual([["a2", "Almacén de Alcañiz", "", "NoAplica"], ["f1", "", "2026-12-23", "Pagados"]]);
    const solo = conSusEnvios(f, [anadidos[1]]);
    expect([solo.lugarOrigen, solo.fechaEntrega, solo.portes, solo.envios.length, solo.envios[0].portes]).toEqual(["Av. del Puerto 10, 46021 Valencia", "2026-12-23", "Pagados", 1, ""]);
    expect(conSusEnvios(f, [...f.envios, ...anadidos]).envios).toHaveLength(3);
  });

  it("la dirección de una carta nueva lleva sus albaranes y facturas", () => {
    const d = documentosDe([{ id: "a1", tipo: "Albaran" }, { id: "f1", tipo: "Factura" }, { id: "a2", tipo: "Albaran" }]);
    expect(consultaDocumentos(d).toString()).toBe("albaran=a1&albaran=a2&factura=f1");
    expect(documentosDeConsulta(new URLSearchParams("albaran=a1&albaran=a2&factura=f1"))).toEqual(d);
    expect(rutaCartaDeAlbaranes(["a1", "a2"])).toBe("/cartas-porte/nuevo?albaran=a1&albaran=a2");
  });

  it("la mercancía peligrosa va con su descripción, su total y su régimen, y se dice si el vehículo ha de cumplir todo el ADR", () => {
    const pintura = (cantidad: string, cambio = {}) => ({
      ...mercanciaVacia(), descripcion: "Esmalte", bultos: "2", pesoKg: "44,8",
      adr: { ...adrVacio(), texto: " UN 1263 PINTURA, 3, II, (D/E) ", categoria: "2", cantidad, medida: "Litros" as const, ...cambio },
    });
    const f = { ...formularioVacio("2026-12-21"), conductorNombre: "Ana", conductorAdrHasta: "2028-05-31" };
    const conLineas = (...lineas: FormularioEnvio["lineas"]) => con(f, { destinatarioNombre: "X", albaranId: "a1", lineas });
    const cuerpo = cuerpoCarta(conLineas({ ...pintura("160"), productoId: "p1", cantidad: "40", unidad: "bote", volumenM3: "0,05" }));
    expect(cuerpo).toMatchObject({ conductorAdrHasta: "2028-05-31", envios: [{ albaranId: "a1" }] });
    expect(cuerpo.envios[0].lineas).toEqual([{
      descripcion: "Esmalte", lote: null, embalaje: null, bultos: 2, pesoKg: 44.8, productoId: "p1", cantidad: 40, unidad: "bote", volumenM3: 0.05,
      adr: { texto: "UN 1263 PINTURA, 3, II, (D/E)", numeroOnu: "1263", categoria: 2, cantidad: 160, medida: "Litros", regimen: "Completo" },
    }]);
    expect(() => cuerpoCarta(conLineas(pintura("1", { texto: " " })))).toThrow(/indica la mercancía peligrosa/);
    expect(() => cuerpoCarta(conLineas(pintura("mucha")))).toThrow(/Mercancía 1/);

    expect(resumenAdr([mercanciaVacia()])).toBeNull();
    expect(resumenAdr([pintura("160"), pintura("20", { texto: "UN 3480 BATERÍAS", medida: "Kilos" }), pintura("900", { regimen: "CantidadLimitada" }), pintura("9", { regimen: "Exento" })])).toEqual({
      categorias: [{ categoria: 2, litros: 160, kilos: 20, puntos: 540 }], puntos: 540, pideAdr: false, kilosLimitada: 44.8,
    });
    expect(resumenAdr([pintura("333,4")])!.pideAdr).toBe(true);
    expect(resumenAdr([pintura("50", { texto: "UN 1005 AMONIACO ANHIDRO", categoria: "1" })])).toMatchObject({ puntos: 1000, pideAdr: false });
    expect(resumenAdr([pintura("0,1", { categoria: "0" })])).toMatchObject({ puntos: 0, pideAdr: true });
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
    expect(pestanaCarta("Envío 2: falta el destinatario.")).toBe("mercancias");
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
    const reparto = screen.getByText("CP2026/00002").closest("tr")!;
    expect(reparto.textContent).toContain("Faltan 2");
    // De un reparto, el primero y cuántos más.
    expect(within(reparto).getByTitle(/Frutería Paqui\s+Bar La Plaza/).textContent).toBe("Frutería Paquiy 1 más");
    expect(reparto.textContent).toContain("AV2026/00031y 1 más");
    expect(screen.getByText("CP2026/00003").closest("tr")!.textContent).toContain("Anulada");

    fireEvent.click(screen.getByRole("button", { name: /^Con datos pendientes/ }));
    expect(screen.getAllByRole("row").slice(1).map((r) => r.textContent)).toEqual([expect.stringContaining("CP2026/00002"), expect.stringContaining("Totales")]);
    fireEvent.click(screen.getByRole("button", { name: /^Anuladas/ }));
    expect(screen.getByText("CP2026/00003")).toBeInTheDocument();
    expect(screen.queryByText("CP2026/00001")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: /^Todas/ }));

    fireEvent.change(screen.getByLabelText("Buscar cartas de porte"), { target: { value: "la plaza" } });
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
    expect(screen.getByText(/requiere la matrícula del semirremolque/)).toBeInTheDocument();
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
      envios: [{ destinatarioClienteId: "k1", destinatarioNombre: null, lugarDestino: "Ctra. de la Isla s/n, 41014 Sevilla" }], lugarOrigen: "Av. del Puerto 10, 46021 Valencia",
      portes: "Debidos", modalidad: "Carretera", transportistaId: "t1", transportistaNombre: null, vehiculoId: "v1", matricula: null, remolqueId: "v2",
      conductorId: "c1", temperatura: "0 a 4 °C",
    });
    expect(cuerpo.envios[0].lineas).toEqual([{ descripcion: "Naranja Navel calibre 3", lote: "L-2612", embalaje: null, bultos: 26, pesoKg: 18200.5, ...SIN_ARTICULO }]);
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
    expect(cuerpo.envios[0].lineas).toHaveLength(2);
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

describe("Carta de porte desde un albarán, con artículos y mercancías peligrosas", () => {
  const ESMALTE = {
    descripcion: "Esmalte 4 l", bultos: 1, pesoKg: 5.6, lote: null, embalaje: "caja", productoId: "p1", cantidad: 1, unidad: "bote", volumenM3: 0.025,
    adr: { texto: "UN 1263 PINTURA, 3, II, (D/E)", numeroOnu: "1263", categoria: 2, cantidad: 4, medida: "Litros", regimen: "Completo" },
  };
  const DE_ALBARAN: CartaPorte = {
    ...CARTA, id: "00000000-0000-0000-0000-000000000000", numeroCompleto: "", matricula: null, vehiculoDescripcion: null, matriculaRemolque: null, remolqueDescripcion: null,
    conductorNombre: null, conductorDocumento: null, envios: [{
      ...ENVIO, albaranId: "a1", albaranNumero: "AV2026/00007", totalBultos: 25, totalPesoKg: 530, lineas: [{ ...ESMALTE, descripcion: "Esmalte blanco", cantidad: 100, bultos: 25, pesoKg: 530, volumenM3: 0.625, adr: { ...ESMALTE.adr, cantidad: 400 } } as EnvioCarta["lineas"][number]],
    }],
  };
  const ALBARANES: EntregaSinCarta[] = [
    { id: "a1", tipo: "Albaran", numeroCompleto: "AV2026/00007", fecha: "2026-12-21", referencia: null, clienteNombre: "Mercados del Sur SL", direccionEnvio: "Ctra. de la Isla", transportistaNombre: null, lineas: 1 },
    { id: "a2", tipo: "Albaran", numeroCompleto: "AV2026/00008", fecha: "2026-12-22", referencia: "OBRA 5", clienteNombre: "Frutería Paqui", direccionEnvio: null, transportistaNombre: "TBA", lineas: 3 },
    { id: "f1", tipo: "Factura", numeroCompleto: "FV2026/00012", fecha: "2026-12-22", referencia: null, clienteNombre: "Bar La Plaza", direccionEnvio: null, transportistaNombre: null, lineas: 1 },
  ];
  let yaEmitidas: PropuestaCarta["yaEmitidas"] = [];
  let avisos: string[] = [];

  // Los otros dos, como llegan de sus documentos.
  const [DE_PAQUI, DE_FACTURA]: EnvioCarta[] = [
    { ...ENVIO, albaranId: "a2", albaranNumero: "AV2026/00008", referencia: "OBRA 5", destinatarioClienteId: null, destinatarioNombre: "Frutería Paqui", lugarDestino: "Calle Mayor 3, Teruel", totalBultos: 2, totalPesoKg: 40, lineas: [{ ...ENVIO.lineas[0], bultos: 2, pesoKg: 40 }] },
    { ...ENVIO, facturaId: "f1", facturaNumero: "FV2026/00012", destinatarioClienteId: null, destinatarioNombre: "Bar La Plaza", lugarDestino: "Pl. Mayor 1, Teruel", totalBultos: 1, totalPesoKg: 12.5, lineas: [{ ...ENVIO.lineas[1], bultos: 1, pesoKg: 12.5 }] },
  ];

  beforeEach(() => {
    get.mockReset(); post.mockReset(); put.mockReset(); del.mockReset(); archivo.mockReset();
    yaEmitidas = [];
    avisos = [];
    get.mockImplementation((ruta: string) => {
      if (ruta.startsWith("/cartas-porte/albaranes")) return Promise.resolve(ALBARANES);
      if (ruta === "/cartas-porte/propuesta?albaranId=a1") return Promise.resolve({ carta: DE_ALBARAN, yaEmitidas, avisos });
      if (ruta === "/cartas-porte/propuesta?albaranId=a2&facturaId=f1") return Promise.resolve({ carta: { ...DE_ALBARAN, envios: [DE_PAQUI, DE_FACTURA] }, yaEmitidas: [], avisos });
      if (ruta === "/cartas-porte/propuesta?albaranId=a1&albaranId=a2&facturaId=f1") return Promise.resolve({ carta: { ...DE_ALBARAN, envios: [...DE_ALBARAN.envios, DE_PAQUI, DE_FACTURA] }, yaEmitidas, avisos });
      if (ruta.startsWith("/productos")) return Promise.resolve({ elementos: [{ id: "p1", referencia: "ESM", nombre: "Esmalte 4 l", tipo: "Bien", activo: true }], total: 1 });
      return respuesta(ruta);
    });
    sesion.guardar({
      token: token(["factura.crear", "factura.leer", "cliente.leer", "producto.leer"]),
      usuario: { id: "u1", email: "ana@empresa.es", nombre: "Ana" } as never,
      empresa: { id: "e1", razonSocial: "Frutas Map SL" } as never,
    });
  });
  afterEach(() => sesion.limpiar());

  async function elegirAlbaran() {
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Desde albaranes" }));
    fireEvent.click(await screen.findByLabelText("Seleccionar albarán AV2026/00007"));
    fireEvent.click(screen.getByRole("button", { name: "Crear carta de porte" }));
    await waitFor(() => expect(campo("cp_destino")).toHaveValue("Ctra. de la Isla s/n, 41014 Sevilla"));
  }

  it("se elige entre los albaranes que no tienen carta y llega con su mercancía y la flota que solo puede ser una", async () => {
    post.mockResolvedValue({ ...DE_ALBARAN, id: "cp9", numeroCompleto: "CP2026/00009" });
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Desde albaranes" }));
    const tabla = await screen.findByRole("table", { name: "Albaranes sin carta de porte" });
    expect(get.mock.calls.some(([r]) => /^\/cartas-porte\/albaranes\?desde=\d{4}-\d{2}-\d{2}$/.test(r))).toBe(true);
    fireEvent.change(screen.getByLabelText("Buscar albaranes"), { target: { value: "obra" } });
    expect(within(tabla).getAllByRole("row")).toHaveLength(2);
    fireEvent.change(screen.getByLabelText("Buscar albaranes"), { target: { value: "" } });
    // Entre los de un transportista.
    fireEvent.change(screen.getByLabelText("Transportista de los albaranes"), { target: { value: "TBA" } });
    expect(within(tabla).getAllByRole("row")[1].textContent).toContain("AV2026/00008");
    fireEvent.change(screen.getByLabelText("Transportista de los albaranes"), { target: { value: "" } });
    fireEvent.click(screen.getByRole("button", { name: "Crear carta de porte" }));
    expect(await screen.findByText("Marca al menos uno.")).toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("Seleccionar albarán AV2026/00007"));
    fireEvent.click(screen.getByRole("button", { name: "Crear carta de porte" }));

    await waitFor(() => expect(campo("cp_destino")).toHaveValue("Ctra. de la Isla s/n, 41014 Sevilla"));
    fireEvent.click(pestana("Transporte"));
    await waitFor(() => expect(campo("cp_vehiculo")).toHaveValue("v1"));
    expect(campo("cp_remolque")).toHaveValue("v2");
    expect(campo("cp_conductor")).toHaveValue("c1");

    // 400 litros de categoría 2 son 1200 puntos: hace falta el certificado del conductor y el equipo del vehículo.
    fireEvent.click(pestana("Mercancías"));
    const cuadro = screen.getByRole("region", { name: "Mercancías peligrosas del vehículo" });
    expect(cuadro.textContent).toContain("1200 puntos y pasa de 1000".replace("1200", (1200).toLocaleString("es-ES")).replace("1000", (1000).toLocaleString("es-ES")));
    expect(cuadro.textContent).toContain("Javier Lahoz no tiene certificado ADR en su ficha.");
    expect(cuadro.textContent).toContain("4521KBD no tiene equipo ADR en la ficha del transportista.");

    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(post).toHaveBeenCalled());
    expect(post.mock.calls[0][0]).toBe("/cartas-porte");
    expect(post.mock.calls[0][1]).toMatchObject({
      vehiculoId: "v1", remolqueId: "v2", conductorId: "c1", envios: [{ albaranId: "a1", lineas: [{ productoId: "p1", cantidad: 100, unidad: "bote", bultos: 25, pesoKg: 530, volumenM3: 0.625 }] }],
    });
  });

  it("un reparto lleva un envío por documento, y cada uno se abre, se ordena, se quita y se corrige", async () => {
    post.mockResolvedValue({ ...DE_ALBARAN, id: "cp9", numeroCompleto: "CP2026/00009", envios: [...DE_ALBARAN.envios, DE_PAQUI, DE_FACTURA] });
    avisos = ["Los documentos llevan conductores distintos (Ana, Luis): elige el de este transporte."];
    yaEmitidas = ["AV2026/00007", "AV2026/00008"].map((documento) => ({ id: "cp1", numeroCompleto: "CP2026/00001", fechaExpedicion: "2026-12-21", documento }));
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Desde albaranes" }));
    fireEvent.click(await screen.findByLabelText("Seleccionar todos"));
    fireEvent.click(screen.getByRole("button", { name: "Crear carta de porte (3)" }));

    fireEvent.click(await screen.findByRole("tab", { name: "Envíos (3)" }));
    expect(screen.getByRole("heading", { name: "Nueva carta de porte con 3 envíos" })).toBeInTheDocument();
    expect(screen.getByText(/Los documentos llevan conductores distintos/)).toBeInTheDocument();
    expect(screen.getByText(/Con carta de porte: /).textContent).toContain("CP2026/00001 (AV2026/00007, AV2026/00008). Al guardar esta tendrán otra.");
    const envio = (n: number) => screen.getByRole("region", { name: `Envío ${n}` });
    expect(envio(2).textContent).toContain("Albarán AV2026/00008Ref. cliente OBRA 5");
    expect(envio(3).textContent).toContain("Factura FV2026/00012");
    expect(screen.getByText("Ocupa el vehículo completo").parentElement!.textContent).toContain("28 bultos · 582,5 kg");
    // La mercancía peligrosa se suma de todo el vehículo.
    expect(screen.getByRole("region", { name: "Mercancías peligrosas del vehículo" }).textContent).toContain((1200).toLocaleString("es-ES"));

    expect(within(envio(2)).queryByLabelText("Lugar de destino (entrega)")).toBeNull();
    fireEvent.click(within(envio(2)).getByRole("button", { expanded: false }));
    fireEvent.change(within(envio(2)).getByLabelText("Lugar de destino (entrega)"), { target: { value: "Mercado central" } });
    fireEvent.change(within(envio(2)).getByLabelText("Portes"), { target: { value: "Pagados" } });
    fireEvent.change(within(envio(2)).getByLabelText("Bultos de la mercancía 1 del envío 2"), { target: { value: "3" } });
    fireEvent.click(screen.getByRole("button", { name: "Bajar el envío 2" }));
    expect(envio(3).textContent).toContain("Frutería Paqui");
    fireEvent.click(screen.getByRole("button", { name: "Quitar el envío 1" }));
    expect(screen.getByRole("tab", { name: "Envíos (2)" })).toBeInTheDocument();
    expect(screen.queryByRole("region", { name: "Mercancías peligrosas del vehículo" })).toBeNull();

    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(post).toHaveBeenCalled());
    expect(post.mock.calls[0][1].envios).toMatchObject([
      { facturaId: "f1", albaranId: null, destinatarioNombre: "Bar La Plaza", portes: null }, { albaranId: "a2", lugarDestino: "Mercado central", portes: "Pagados", referencia: "OBRA 5", lineas: [{ bultos: 3 }] },
    ]);
  });

  it("a una carta con un envío se le añaden otros y, si el que falla es uno cerrado, se abre", async () => {
    await elegirAlbaran();
    fireEvent.click(pestana("Mercancías"));
    fireEvent.click(screen.getByRole("button", { name: "Desde albaranes" }));
    // El suyo ya no se ofrece.
    await screen.findByLabelText("Seleccionar albarán AV2026/00008");
    expect(screen.queryByLabelText("Seleccionar albarán AV2026/00007")).toBeNull();
    fireEvent.click(screen.getByLabelText("Seleccionar todos"));
    fireEvent.click(screen.getByRole("button", { name: "Añadir a la carta de porte (2)" }));
    expect(await screen.findByRole("tab", { name: "Envíos (3)" })).toHaveAttribute("aria-selected", "true");
    expect(screen.getByRole("region", { name: "Envío 1" }).textContent).toContain("Albarán AV2026/00007");

    // Otro escrito a mano se abre vacío: sin destinatario no se guarda.
    fireEvent.click(screen.getByRole("button", { name: "Manual" }));
    const cuarto = () => screen.getByRole("region", { name: "Envío 4" });
    fireEvent.click(within(cuarto()).getByRole("button", { expanded: true }));
    fireEvent.click(pestana("Datos"));
    expect(screen.queryByLabelText("Lugar de destino (entrega)")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText("Envío 4: indica el destinatario: selecciona un cliente o escribe su nombre.")).toBeInTheDocument();
    expect(within(cuarto()).getByLabelText("Nombre o razón social")).toBeInTheDocument();
    expect(post).not.toHaveBeenCalled();
  });

  it("avisa si el albarán ya tiene carta y dice qué falla si no se puede leer", async () => {
    yaEmitidas = [{ id: "cp1", numeroCompleto: "CP2026/00001", fechaExpedicion: "2026-12-21", documento: "AV2026/00007" }];
    await elegirAlbaran();
    expect(screen.getByText(/El albarán AV2026\/00007 ya tiene la carta de porte/).textContent).toContain("CP2026/00001. Al guardar esta tendrá otra.");
  });

  it("un artículo trae sus bultos y su peso, se recalculan con la cantidad y lo corregido de su ADR se queda", async () => {
    post.mockImplementation((_: string, { lineas: [l] }: { lineas: { cantidad: number; aGranel: boolean }[] }) =>
      Promise.resolve([{ ...ESMALTE, cantidad: l.cantidad, bultos: Math.ceil(l.cantidad / 4), pesoKg: l.cantidad * 5.3, adr: { ...ESMALTE.adr, cantidad: l.cantidad * 4 } }]));
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nueva carta de porte" }));
    fireEvent.click(pestana("Mercancías"));
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir artículo" }));
    fireEvent.change(screen.getByLabelText("Artículo"), { target: { value: "esm" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Esmalte 4 l/ }));
    await waitFor(() => expect(screen.getByLabelText("Mercancía 1")).toHaveValue("Esmalte 4 l"));
    expect(screen.queryByLabelText("Mercancía 2")).toBeNull();
    expect(post).toHaveBeenLastCalledWith("/cartas-porte/calcular", { lineas: [{ productoId: "p1", cantidad: 1, aGranel: false }] });

    fireEvent.change(screen.getByLabelText("Descripción ADR de la mercancía 1"), { target: { value: "UN 1263 PINTURA, 3, III, (D/E)" } });
    fireEvent.change(screen.getByLabelText("Cantidad de la mercancía 1"), { target: { value: "10" } });
    fireEvent.blur(screen.getByLabelText("Cantidad de la mercancía 1"));
    await waitFor(() => expect(screen.getByLabelText("Bultos de la mercancía 1")).toHaveValue("3"));
    expect(screen.getByLabelText("Peso de la mercancía 1")).toHaveValue("53");
    expect(screen.getByLabelText("Cantidad ADR de la mercancía 1")).toHaveValue("40");
    expect(screen.getByLabelText("Descripción ADR de la mercancía 1")).toHaveValue("UN 1263 PINTURA, 3, III, (D/E)");
    expect(screen.getByText(/sin certificado ADR/)).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "La mercancía 1 no es peligrosa" }));
    expect(screen.queryByRole("region", { name: "Mercancías peligrosas del vehículo" })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "La mercancía 1 es peligrosa" }));
    expect(screen.getByLabelText("Régimen ADR de la mercancía 1")).toHaveValue("Completo");
  });
});

describe("DeCA: documento electrónico de control", () => {
  const URL_DECA = "https://erp.ejemplo.es/deca/AAAAAAAAAAAAAAAAAAAAAA/BBBBBBBBBBBBBBBBBBBBBB";
  const PENDIENTE: CartaPorte = { ...CARTA, estadoDeca: "Pendiente" };
  const DECA: Deca = { url: URL_DECA, emitidoEn: "2026-12-21T08:30:00Z", modificadoEn: null, version: 1, descargaHasta: "2027-12-22", cambios: [] };
  const EMITIDA: CartaPorte = { ...CARTA, estadoDeca: "Emitido", deca: DECA };
  let carta: CartaPorte;

  beforeEach(() => {
    get.mockReset(); post.mockReset(); put.mockReset(); del.mockReset(); archivo.mockReset();
    sesion.guardar({
      token: token(["factura.crear", "factura.leer", "cliente.leer", "empresa.ajustes"]),
      usuario: { id: "u1", email: "ana@empresa.es", nombre: "Ana" } as never,
      empresa: { id: "e1", razonSocial: "Frutas Map SL" } as never,
    });
    Object.assign(URL, { createObjectURL: vi.fn(() => "blob:fichero"), revokeObjectURL: vi.fn() });
    archivo.mockResolvedValue(new Blob(["x"]));
    get.mockImplementation((ruta: string) => {
      if (ruta === "/cartas-porte") return Promise.resolve([resumen(carta)]);
      if (ruta === "/cartas-porte/cp1") return Promise.resolve(carta);
      if (ruta === "/transportistas") return Promise.resolve([{ ...TBA, email: "trafico@bajoaragon.example", conductores: [{ ...TBA.conductores[0], telefono: "600 111 222" }] }]);
      return respuesta(ruta);
    });
  });
  afterEach(() => sesion.limpiar());

  it("las versiones van de la última a la emitida, con sus cambios; WhatsApp lleva al móvil del conductor", () => {
    const cambio = (version: number, dato: string) => ({ version, momento: `2026-12-21T1${version}:00:00Z`, motivo: `Motivo ${version}`, dato, antes: "a", ahora: "b" });
    const v = versionesDeca({ ...DECA, version: 3, cambios: [cambio(2, "Vehículo"), cambio(2, "Conductor"), cambio(3, "Lugar de destino")] });
    expect(v.map((x) => [x.version, x.motivo, x.cambios.length])).toEqual([[3, "Motivo 3", 1], [2, "Motivo 2", 2], [1, "", 0]]);

    expect(enlaceWhatsApp("600 111 222", "a b")).toBe("https://wa.me/34600111222?text=a%20b");
    expect(enlaceWhatsApp("+351 912 345 678", "x")).toBe("https://wa.me/351912345678?text=x");
    expect(enlaceWhatsApp("0033 6 12 34 56 78", "x")).toBe("https://wa.me/33612345678?text=x");
    expect(enlaceWhatsApp("978 83 00 00", "x")).toBe("https://wa.me/?text=x");
    expect(enlaceWhatsApp("", "x")).toBe("https://wa.me/?text=x");
  });

  it("la lista separa las que están sin DeCA y desde la ficha se emite", async () => {
    carta = PENDIENTE;
    montar();
    expect(await screen.findByRole("button", { name: /^Sin DeCA 1/ })).toBeInTheDocument();
    fireEvent.click((await screen.findAllByText("CP2026/00001"))[0]);
    expect(await screen.findByText("DeCA pendiente de emitir")).toBeInTheDocument();
    fireEvent.click(pestana("DeCA"));

    // El DeCA sale de lo guardado: con cambios sin guardar no se emite.
    fireEvent.click(pestana("Notas"));
    fireEvent.change(campo("cp_obs"), { target: { value: "Muelle 3" } });
    fireEvent.click(pestana("DeCA"));
    expect(screen.getByRole("button", { name: "Emitir DeCA" })).toBeDisabled();
    expect(screen.getByText(/Guarda los cambios de la carta/)).toBeInTheDocument();
    fireEvent.click(pestana("Notas"));
    fireEvent.change(campo("cp_obs"), { target: { value: "" } });
    fireEvent.click(pestana("DeCA"));

    post.mockRejectedValueOnce(new ApiError("Falta la dirección de internet desde la que se descargan los DeCA.", 400, "cartaporte.deca_sin_direccion"));
    fireEvent.click(screen.getByRole("button", { name: "Emitir DeCA" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Falta la dirección de internet");

    post.mockResolvedValueOnce(EMITIDA);
    fireEvent.click(screen.getByRole("button", { name: "Emitir DeCA" }));
    expect(await screen.findByText(/DeCA emitido. Entrega/)).toBeInTheDocument();
    expect(post).toHaveBeenLastCalledWith("/cartas-porte/cp1/deca");
    expect(campo("cp_deca_url")).toHaveValue(URL_DECA);
    expect(await screen.findByRole("img", { name: "Código QR del DeCA CP2026/00001" })).toHaveAttribute("src", "blob:fichero");
  });

  it("dice lo que falta para emitirlo, o por qué no hace falta", async () => {
    carta = { ...PENDIENTE, datosPendientes: ["domicilio del cargador", "fecha de carga"] };
    const { unmount } = montar();
    fireEvent.click((await screen.findAllByText("CP2026/00001"))[0]);
    fireEvent.click(await screen.findByRole("tab", { name: "DeCA" }));
    expect(screen.getByText("Para emitirlo falta: domicilio del cargador, fecha de carga.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Emitir DeCA" })).toBeDisabled();
    unmount();

    carta = { ...CARTA, exencionDeca: "Mudanza" };
    await abrirCarta();
    expect(screen.getByText("DeCA no necesario")).toBeInTheDocument();
    fireEvent.click(pestana("DeCA"));
    expect(screen.getByText("Transporte exento de DeCA. Mudanza.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Emitir DeCA" })).toBeNull();
  });

  it("emitido se manda por correo o WhatsApp y se descarga cada versión", async () => {
    carta = {
      ...EMITIDA,
      deca: { ...DECA, version: 2, modificadoEn: "2026-12-21T12:00:00Z", cambios: [{ version: 2, momento: "2026-12-21T12:00:00Z", motivo: "Avería", dato: "Vehículo", antes: "1111AAA", ahora: "4521KBD" }] },
    };
    await abrirCarta();
    fireEvent.click(pestana("DeCA"));

    expect(campo("cp_deca_email")).toHaveValue("trafico@bajoaragon.example");
    post.mockResolvedValueOnce({ enviadoA: "trafico@bajoaragon.example" });
    fireEvent.click(screen.getByRole("button", { name: "Enviar" }));
    expect(await screen.findByText("Enviado a trafico@bajoaragon.example.")).toBeInTheDocument();
    expect(post).toHaveBeenCalledWith("/cartas-porte/cp1/deca/enviar", { email: "trafico@bajoaragon.example" });

    const whatsapp = screen.getByRole("link", { name: "WhatsApp a Javier Lahoz" });
    expect(whatsapp.getAttribute("href")).toContain("https://wa.me/34600111222?text=");
    expect(decodeURIComponent(whatsapp.getAttribute("href")!)).toContain(URL_DECA);

    expect(screen.getByText("Avería")).toBeInTheDocument();
    expect(screen.getByText("1111AAA").tagName).toBe("S");
    fireEvent.click(screen.getByRole("button", { name: "PDF de la versión 1" }));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/cartas-porte/cp1/deca/1"));
  });

  it("un cambio que se lee en el DeCA pide su motivo; sin él no se guarda", async () => {
    carta = EMITIDA;
    await abrirCarta();
    const pide = () => new ApiError("El DeCA ya está emitido: indica por qué cambia (lugar de destino).", 400, "cartaporte.deca_motivo");
    fireEvent.change(campo("cp_destino"), { target: { value: "Mercamadrid, Madrid" } });

    put.mockRejectedValueOnce(pide());
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    let dialogo = await screen.findByRole("alertdialog", { name: "Motivo del cambio" });
    expect(dialogo).toHaveTextContent("indica por qué cambia (lugar de destino)");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Cancelar" }));
    expect(await screen.findByText("Falta el motivo del cambio.")).toBeInTheDocument();
    expect(campo("cp_destino")).toHaveValue("Mercamadrid, Madrid");

    put.mockRejectedValueOnce(pide()).mockRejectedValueOnce(pide());
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    dialogo = await screen.findByRole("alertdialog", { name: "Motivo del cambio" });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Guardar" }));
    expect(await within(dialogo).findByRole("alert")).toHaveTextContent("indica por qué cambia");

    put.mockResolvedValueOnce({ ...EMITIDA, deca: { ...DECA, version: 2 } });
    fireEvent.change(within(dialogo).getByLabelText("Motivo"), { target: { value: "Cambia la entrega" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText("Carta de porte CP2026/00001 guardada. DeCA modificado: entrega la copia nueva al conductor.")).toBeInTheDocument();
    expect(put).toHaveBeenLastCalledWith("/cartas-porte/cp1", expect.objectContaining({ envios: [expect.objectContaining({ lugarDestino: "Mercamadrid, Madrid" })], motivoCambio: "Cambia la entrega", exencionDeca: "Ninguna" }));
  });

  it("una carta nueva para un cliente extranjero no lo necesita", async () => {
    carta = CARTA;
    const base = get.getMockImplementation()!;
    get.mockImplementation((ruta: string) => (ruta === "/clientes" ? Promise.resolve([{ ...CLIENTE, id: "k2", nombre: "Primeurs de Provence", pais: "FR", sujetoId: null, transportistaHabitualId: null }, CLIENTE]) : base(ruta)));
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nueva carta de porte" }));
    const elegir = async (id: string) => {
      await waitFor(() => expect(within(campo("cp_cliente")).queryAllByRole("option").some((o) => (o as HTMLOptionElement).value === id)).toBe(true));
      fireEvent.change(campo("cp_cliente"), { target: { value: id } });
      fireEvent.click(pestana("Transporte"));
    };
    await elegir("k2");
    expect(campo("cp_exencion")).toHaveValue("Internacional");
    fireEvent.click(pestana("Datos"));
    await elegir("k1");
    expect(campo("cp_exencion")).toHaveValue("Ninguna");
  });
});
