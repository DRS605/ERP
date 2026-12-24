import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { sesion } from "../lib/sesion";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));

import { Clientes } from "./Clientes";
import { Proveedores } from "./Proveedores";

// T1: ficha de cliente/proveedor con pestañas, todos los campos de la API y el NIF comprobado contra el sujeto.
const CLIENTE = {
  id: "c1", codigo: "12", nombre: "Mercados Levante SA", nombreComercial: "Plataforma Norte", nifFiscal: "A58818501", nifIva: null,
  email: "compras@levante.es", calle: "Av. del Puerto 1", codigoPostal: "46024", poblacion: "Valencia", provincia: "Valencia", pais: "ES",
  porcentajeIrpfDefecto: 0, activo: true, recargoEquivalencia: false, iban: "ES9121000418450200051332", mandatoReferencia: "MND-12",
  mandatoFecha: "2026-01-15", tipo: "Mayorista", formaPagoDefectoId: "fp1", limiteRiesgo: 30000, esAdministracionPublica: false,
  dir3OficinaContable: null, dir3OrganoGestor: null, dir3UnidadTramitadora: null, actividadNegocioId: null, comercialId: "co1",
  tarifaId: null, zonaRepartoId: "z1", transportistaHabitualId: null, sujetoId: "s1",
  // T3a: condiciones de venta, notas y potencial.
  esPotencial: false, descuentoProntoPago: 2, portes: "Debidos", incoterm: "FCA",
  observaciones: "Pide siempre certificado de origen.", observacionesDocumentos: "Descargar en muelle 3.",
  // T3b: régimen de IVA y modelo 347.
  regimenIva: "General", excluirModelo347: false,
};
const OTRO = {
  ...CLIENTE, id: "c2", codigo: "13", nombre: "Bar La Plaza", nombreComercial: null, nifFiscal: "77889900D", poblacion: "Alcañiz", sujetoId: "s2",
  esPotencial: true, descuentoProntoPago: 0, portes: "NoAplica", incoterm: null, observaciones: null, observacionesDocumentos: null,
};
const PROVEEDOR = {
  id: "p1", codigo: "3", nombre: "Mercados Levante SA", nombreComercial: null, nifFiscal: "A58818501", nifIva: null, email: null,
  calle: "", codigoPostal: "", poblacion: "Valencia", provincia: "", pais: "ES", porcentajeIrpfDefecto: 0, claveRetencion: null,
  activo: true, esAcreedor: false, tipoAcreedor: null, formaPago: "Transferencia", formaPagoDefectoId: null, limiteRiesgo: null, iban: null, tipo: null,
  actividadNegocioId: null, sujetoId: "s1",
  // T5a: condiciones de compra, notas y parte fiscal.
  descuentoProntoPago: 0, portes: "NoAplica", incoterm: null, transportistaHabitualId: null, plazoEntregaDias: null, pedidoMinimo: null,
  observacionesDocumentos: null, observaciones: null, regimenIva: "General", codigoIvaDefecto: null, criterioCaja: false, excluirModelo347: false,
};

// T5b: tipos de acreedor con su propuesta fiscal (GET /proveedores/tipos-acreedor).
const TIPOS_ACREEDOR = [
  { tipo: "Servicios", nombre: "Servicios", descripcion: "Mantenimiento, limpieza…", cuentaGasto: "629", regimenIva: "General", codigoIvaDefecto: null, irpfPersonaFisica: 0, irpfEntidad: 0, claveRetencion: null },
  { tipo: "Profesional", nombre: "Profesional independiente", descripcion: "Abogados, asesores…", cuentaGasto: "623", regimenIva: "General", codigoIvaDefecto: null, irpfPersonaFisica: 15, irpfEntidad: 0, claveRetencion: "G01" },
  { tipo: "Arrendador", nombre: "Arrendador de inmueble", descripcion: "Alquiler de local…", cuentaGasto: "621", regimenIva: "General", codigoIvaDefecto: null, irpfPersonaFisica: 19, irpfEntidad: 19, claveRetencion: "ARR" },
  { tipo: "Suministros", nombre: "Suministros", descripcion: "Luz, agua…", cuentaGasto: "628", regimenIva: "General", codigoIvaDefecto: null, irpfPersonaFisica: 0, irpfEntidad: 0, claveRetencion: null },
  { tipo: "Aseguradora", nombre: "Aseguradora", descripcion: "Primas de seguros", cuentaGasto: "625", regimenIva: "Exento", codigoIvaDefecto: null, irpfPersonaFisica: 0, irpfEntidad: 0, claveRetencion: null },
];

// T5a: catálogo de IVA de la empresa (el IVA por defecto del proveedor se elige entre los de la clase de su régimen).
const TIPOS_IVA = [
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21, clase: "Ordinario", activo: true },
  { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, clase: "Ordinario", activo: true },
  { codigo: "IVA0", nombre: "Exento", porcentaje: 0, clase: "Exento", activo: true },
  { codigo: "INTRA", nombre: "Intracomunitaria", porcentaje: 0, clase: "Intracomunitario", activo: true },
  { codigo: "REAGP105", nombre: "REAGP ganadería y pesca", porcentaje: 10.5, clase: "AgriculturaCompensacion", activo: true },
  { codigo: "REAGP12", nombre: "REAGP agrícola", porcentaje: 12, clase: "AgriculturaCompensacion", activo: true },
  { codigo: "EXPORT", nombre: "Exportación", porcentaje: 0, clase: "Exportacion", activo: true },
];

// T2: contacto común del sujeto (teléfonos, emails por documento, personas y direcciones).
const FICHAS_S1 = [
  { rol: "cliente", id: "c1", codigo: "12", nombre: "Mercados Levante SA", nombreComercial: "Plataforma Norte", activo: true },
  { rol: "proveedor", id: "p1", codigo: "3", nombre: "Mercados Levante SA", nombreComercial: null, activo: true },
];
const CONTACTO_S1 = {
  sujetoId: "s1", telefono: "963 00 00 00", movil: null, fax: null, web: "https://levante.es",
  emails: [{ id: "e1", email: "facturas@levante.es", uso: "Facturas", descripcion: "Administración" }],
  contactos: [{ id: "k1", nombre: "Ana Pérez", cargo: "Jefa de compras", departamento: "Compras", telefono: null, movil: "600 11 22 33", email: "ana@levante.es", principal: true, notas: null }],
  direcciones: [{
    id: "d1", uso: "Envio", nombre: "Almacén", calle: "Pol. Ind. El Bony 3", codigoPostal: "46470", poblacion: "Catarroja", provincia: "Valencia", pais: "ES",
    predeterminada: true, contacto: "Luis", telefono: null, observaciones: "De 7:00 a 14:00",
  }],
  fichas: FICHAS_S1,
};
const CONTACTO_S2 = { sujetoId: "s2", telefono: null, movil: null, fax: null, web: null, emails: [], contactos: [], direcciones: [], fichas: [{ rol: "cliente", id: "c2", codigo: "13", nombre: "Bar La Plaza", nombreComercial: null, activo: true }] };

// T4a: cuentas bancarias del sujeto (una para cobrarle y otra para pagarle).
const BANCOS_S1 = {
  sujetoId: "s1",
  cuentas: [
    {
      id: "b1", iban: "ES9121000418450200051332", ibanFormateado: "ES91 2100 0418 4502 0005 1332", bic: "CAIXESBBXXX", entidad: "CaixaBank", titular: null,
      predeterminadaCobros: true, predeterminadaPagos: false, activa: true, notas: null, esSepa: true, ibanValido: true,
    },
    {
      id: "b2", iban: "ES7000491500010512345678", ibanFormateado: "ES70 0049 1500 0105 1234 5678", bic: "BSCHESMMXXX", entidad: "Banco Santander", titular: "Levante Pagos SL",
      predeterminadaCobros: false, predeterminadaPagos: true, activa: true, notas: null, esSepa: true, ibanValido: true,
    },
  ],
  fichas: FICHAS_S1,
};

// T4b: mandatos SEPA del sujeto en la empresa activa.
const MANDATO = {
  id: "m1", sujetoId: "s1", referencia: "MND-12", esquema: "Core", tipo: "Recurrente", fechaFirma: "2026-01-15", cuentaId: "b1",
  iban: "ES9121000418450200051332", ibanFormateado: "ES91 2100 0418 4502 0005 1332", entidad: "CaixaBank", bic: "CAIXESBBXXX", titular: null,
  cuentaActiva: true, cuentaPredeterminada: true, fechaBaja: null, motivoBaja: null, notas: null, creadoEn: "2026-01-15T10:00:00Z",
  adeudos: 0, ultimoCargo: null, ultimaReferencia: null, ultimoIban: null, estado: "Vigente", aviso: null, caducaEl: "2029-01-15",
  siguienteSecuencia: "FRST", modificacion: null, codigoEsquema: "CORE", presentado: false,
};
const PRESENTADO = {
  ...MANDATO, referencia: "MND-12B", adeudos: 3, ultimoCargo: "2026-11-05", ultimaReferencia: "MND-12", ultimoIban: "ES9121000418450200051332",
  siguienteSecuencia: "RCUR", modificacion: { referenciaAnterior: "MND-12", ibanAnterior: null, otraEntidad: false }, presentado: true,
};
let mandatosS1: unknown[] = [MANDATO];

const ESPECIALES = {
  nombre: "Mercados Levante SA", tarifaId: "t1", tarifa: "General", deLaEmpresa: null, tipoId: null, tipo: null, preciosDeSuTipo: 0,
  delGrupo: {
    id: "h1", fechaInicio: null, fechaFin: null, notas: null, divisa: "EUR", preciosConIva: false, permiteCambiarPrecio: true, sumaDescuentos: true, vigente: true, actualizadoEn: "2026-01-15T10:00:00Z",
    precios: [{
      id: "l1", ambito: "Todos", productoId: null, familiaId: null, nombre: "Todos los artículos", codigo: null, familia: null, activo: true, unidad: null, precioPor: 1, factor: 1, unidadBase: null, precioFicha: null,
      coste: null, porcentajeIva: null, hoy: null, precios: [{ desde: null, hasta: null, cantidadDesde: 0, precio: null, descuento: 5, variacion: 0, vigente: true, proceso: "Manual", actualizadoEn: "2026-01-15T10:00:00Z" }],
    }],
  },
};

let identificacion: unknown = null;

function respuesta(ruta: string) {
  if (ruta === "/clientes") return Promise.resolve([CLIENTE, OTRO]);
  if (ruta === "/proveedores") return Promise.resolve([PROVEEDOR]);
  if (ruta === "/comerciales") return Promise.resolve([{ id: "co1", nombre: "Marta Ruiz", activo: true }, { id: "co2", nombre: "Jorge Gil", activo: true }]);
  if (ruta === "/zonas-reparto") return Promise.resolve([{ id: "z1", nombre: "Centro", codigo: "Z1", activa: true }]);
  if (ruta.startsWith("/formas-pago")) return Promise.resolve([{ id: "fp1", nombre: "Recibo 30 días", activo: true }]);
  if (ruta === "/tipos-tercero") return Promise.resolve([{ id: "t1", nombre: "Mayorista", ambito: "Cliente", activo: true }]);
  if (ruta === "/impuestos/claves-retencion") return Promise.resolve([{ codigo: "H01", nombre: "Agricultura", modelo: 111 }]);
  if (ruta === "/tipos-iva") return Promise.resolve(TIPOS_IVA);
  if (ruta === "/transportistas") return Promise.resolve([{ id: "tr1", nombre: "Transportes Turia", activo: true }]);
  if (ruta === "/proveedores/tipos-acreedor") return Promise.resolve(TIPOS_ACREEDOR);
  if (ruta.endsWith("/siguiente-codigo")) return Promise.resolve({ codigo: "14" });
  if (ruta.startsWith("/sujetos/identificar")) return Promise.resolve(identificacion);
  if (ruta === "/sujetos/s1/contactabilidad") return Promise.resolve(CONTACTO_S1);
  if (ruta === "/sujetos/s2/contactabilidad") return Promise.resolve(CONTACTO_S2);
  if (ruta === "/sujetos/s1/bancos") return Promise.resolve(BANCOS_S1);
  if (ruta === "/sujetos/s1/mandatos") return Promise.resolve(mandatosS1);
  if (ruta === "/sujetos/s2/bancos") return Promise.resolve({ sujetoId: "s2", cuentas: [], fichas: CONTACTO_S2.fichas });
  if (ruta.startsWith("/comprobar-iban")) {
    const iban = decodeURIComponent(ruta.split("iban=")[1] ?? "").replace(/\s/g, "").toUpperCase();
    return Promise.resolve(
      iban === "ES4330580099062712345678"
        ? { valido: true, iban, formateado: "ES43 3058 0099 0627 1234 5678", pais: "ES", esSepa: true, entidad: "Cajamar Caja Rural", bic: "CCRIES2AXXX", error: null }
        : { valido: false, iban, formateado: null, pais: "ES", esSepa: false, entidad: null, bic: null, error: `El IBAN «${iban}» no es válido: los dígitos de control no cuadran.` },
    );
  }
  return Promise.resolve([]);
}

function montar(ui: React.JSX.Element) {
  return render(<ProveedorToast>{ui}</ProveedorToast>);
}

function entrarCon(permisos: string[]) {
  const carga = btoa(JSON.stringify({ sub: "u1", permiso: permisos })).replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
  sesion.guardar({ token: `cabecera.${carga}.firma`, usuario: { id: "u1", email: "ana@empresa.es", nombre: "Ana" } as never, empresa: { id: "e1", razonSocial: "Empresa SL" } as never });
}
afterEach(() => sesion.limpiar());

const pestana = (nombre: string) => screen.getByRole("tab", { name: new RegExp(`^${nombre}`) });
const cambiar = (etiqueta: string, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });

beforeEach(() => {
  identificacion = null;
  mandatosS1 = [MANDATO];
  get.mockReset();
  post.mockReset();
  put.mockReset();
  del.mockReset();
  archivo.mockReset();
  get.mockImplementation(respuesta);
  post.mockResolvedValue({ id: "nuevo" });
  put.mockResolvedValue({});
});

describe("Ficha de cliente con pestañas", () => {
  it("la lista muestra razón social, nombre comercial y NIF, y se puede buscar", async () => {
    montar(<Clientes />);
    expect(await screen.findByText("Mercados Levante SA")).toBeInTheDocument();
    expect(screen.getByText("Plataforma Norte")).toBeInTheDocument();
    expect(screen.getByText("A58818501")).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText("Buscar clientes"), { target: { value: "alcañiz" } });
    expect(screen.queryByText("Mercados Levante SA")).not.toBeInTheDocument();
    expect(screen.getByText("Bar La Plaza")).toBeInTheDocument();
  });

  it("abre la ficha con sus pestañas y cada dato en la suya", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));

    const pestanas = screen.getAllByRole("tab").map((t) => t.textContent);
    expect(pestanas).toEqual(["Datos", "Contacto", "Personas", "Direcciones", "Comercial", "Situación", "Riesgo", "Avales", "Fiscal", "Bancos", "Empresa", "Bloqueos", "Notas"]);
    expect(screen.getByRole("region", { name: "Plataforma Norte" })).toBeInTheDocument();
    expect((screen.getByLabelText("Nombre comercial") as HTMLInputElement).value).toBe("Plataforma Norte");
    expect((screen.getByLabelText("NIF") as HTMLInputElement).value).toBe("A58818501");
    expect((screen.getByLabelText("Domicilio") as HTMLInputElement).value).toBe("Av. del Puerto 1");
    expect((screen.getByLabelText("Provincia") as HTMLInputElement).value).toBe("Valencia");

    fireEvent.click(pestana("Contacto"));
    expect((screen.getByLabelText("Email de facturación") as HTMLInputElement).value).toBe("compras@levante.es");
    await waitFor(() => expect((screen.getByLabelText("Teléfono") as HTMLInputElement).value).toBe("963 00 00 00"));
    expect((screen.getByLabelText("Email 1") as HTMLInputElement).value).toBe("facturas@levante.es");

    fireEvent.click(pestana("Comercial"));
    await waitFor(() => expect((screen.getByLabelText("Agente comercial") as HTMLSelectElement).value).toBe("co1"));
    expect((screen.getByLabelText("Zona de reparto") as HTMLSelectElement).value).toBe("z1");
    expect((screen.getByLabelText("Forma de pago") as HTMLSelectElement).value).toBe("fp1");
    expect(screen.queryByLabelText("Límite de riesgo (€)")).not.toBeInTheDocument();

    fireEvent.click(pestana("Bancos"));
    const fila = (await screen.findAllByText("ES91 2100 0418 4502 0005 1332"))[0].closest("tr") as HTMLElement;
    expect(within(fila).getByText("CaixaBank")).toBeInTheDocument();
    expect(within(fila).getByText("Cobros")).toBeInTheDocument();
    const otra = screen.getByText("ES70 0049 1500 0105 1234 5678").closest("tr") as HTMLElement;
    expect(within(otra).getByText("Levante Pagos SL")).toBeInTheDocument();
    expect(within(otra).getByText("Pagos")).toBeInTheDocument();
    expect(screen.getByText(/Común a todas las fichas de este NIF \(proveedor 3\)/)).toBeInTheDocument();
    const mandato = (await screen.findByText("MND-12")).closest("tr") as HTMLElement;
    expect(within(mandato).getByText("CORE")).toBeInTheDocument();
    expect(within(mandato).getByText("15/01/2026")).toBeInTheDocument();
    expect(within(mandato).getByText("Vigente")).toBeInTheDocument();
    expect(within(mandato).getByText("Próximo FRST")).toBeInTheDocument();
  });

  it("la pestaña Precios enseña sus precios especiales y cuántos son; sin permiso de artículos no está", async () => {
    entrarCon(["cliente.leer", "producto.leer"]);
    get.mockImplementation((ruta: string) => ruta === "/precios-especiales?clienteId=c1" ? Promise.resolve(ESPECIALES) : respuesta(ruta));
    const { unmount } = montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Precios"));
    expect(await screen.findByText("Se aplican antes que la tarifa General.")).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "Precios (1)" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "+ Poner precio" })).not.toBeInTheDocument();
    unmount();

    entrarCon(["cliente.leer"]);
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    expect(screen.queryByRole("tab", { name: /^Precios/ })).not.toBeInTheDocument();
  });

  it("los DIR3 solo aparecen si es Administración pública", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Bar La Plaza"));
    fireEvent.click(pestana("Fiscal"));
    expect(screen.queryByLabelText("DIR3 oficina contable")).not.toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("Administración pública (factura electrónica por FACe)"));
    expect(screen.getByLabelText("DIR3 oficina contable")).toBeInTheDocument();
  });

  it("al guardar envía todos los campos de la ficha, no solo los visibles", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Comercial"));
    await waitFor(() => expect(screen.getAllByRole("option", { name: "Jorge Gil" }).length).toBe(1));
    cambiar("Agente comercial", "co2");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(put).toHaveBeenCalled());
    const [ruta, cuerpo] = put.mock.calls[0] as [string, Record<string, unknown>];
    expect(ruta).toBe("/clientes/c1");
    expect(cuerpo).toMatchObject({
      comercialId: "co2", nombre: "Mercados Levante SA", nombreComercial: "Plataforma Norte", nifFiscal: "A58818501",
      calle: "Av. del Puerto 1", zonaRepartoId: "z1", tipo: "Mayorista",
    });
    // El mandato SEPA tampoco: se gestiona en la sección de mandatos (la API conserva el de la ficha).
    expect(cuerpo).not.toHaveProperty("mandatoReferencia");
    expect(cuerpo).not.toHaveProperty("mandatoFecha");
    // El IBAN no va en la ficha: es la cuenta predeterminada para cobros del sujeto (pestaña Bancos).
    expect(cuerpo).not.toHaveProperty("iban");
    // El límite de riesgo no va con la ficha: se cambia en su pestaña, con su motivo.
    expect(cuerpo).not.toHaveProperty("limiteRiesgo");
    expect(cuerpo).toMatchObject({ descuentoProntoPago: 2, portes: "Debidos", incoterm: "FCA", esPotencial: false, observacionesDocumentos: "Descargar en muelle 3." });
    expect(cuerpo).toMatchObject({ regimenIva: "General", excluirModelo347: false, informarPlastico: false, exencionPlastico: null, declaracionPlastico: null });
    expect(cuerpo).toMatchObject({ facturarAId: null, divisa: null, idioma: null, esParticular: false, esVinculado: false, concurso: null, albaranValorado: false, agrupacionFactura: "TodoJunto", agrupacionAlbaran: "Indiferente", periodicidadFactura: "Mensual" });
    expect(Object.keys(cuerpo)).toHaveLength(45);
  });

  it("un alta nueva propone el siguiente código y exige la razón social", async () => {
    montar(<Clientes />);
    await screen.findByText("Mercados Levante SA");
    fireEvent.click(screen.getByText("+ Nuevo cliente"));
    await waitFor(() => expect((screen.getByLabelText("Código") as HTMLInputElement).placeholder).toBe("14"));

    fireEvent.click(pestana("Bancos"));
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("Indica la razón social");
    expect(pestana("Datos")).toHaveAttribute("aria-selected", "true");
    expect(post).not.toHaveBeenCalled();
  });

  it("un alta lleva el IBAN predeterminado y después completa la cuenta que creó con lo escrito en Bancos", async () => {
    post.mockResolvedValue({ id: "c9", sujetoId: "s9" });
    get.mockImplementation((ruta: string) =>
      ruta === "/sujetos/s9/bancos"
        ? Promise.resolve({
            sujetoId: "s9",
            cuentas: [{ id: "b9", iban: "ES4330580099062712345678", ibanFormateado: "ES43 3058 0099 0627 1234 5678", bic: "CCRIES2AXXX", entidad: "Cajamar Caja Rural", titular: null, predeterminadaCobros: true, predeterminadaPagos: true, activa: true, notas: null, esSepa: true, ibanValido: true }],
            fichas: [],
          })
        : respuesta(ruta),
    );
    montar(<Clientes />);
    await screen.findByText("Mercados Levante SA");
    fireEvent.click(screen.getByText("+ Nuevo cliente"));
    cambiar("Razón social o nombre y apellidos", "Frutas del Turia SL");
    fireEvent.click(pestana("Bancos"));
    fireEvent.click(screen.getByText("+ Añadir cuenta"));
    cambiar("IBAN", "ES4330580099062712345678");
    cambiar("Titular (si no es el propio tercero)", "Juan Turia");
    fireEvent.click(screen.getByText("+ Añadir cuenta"));
    cambiar("IBAN", "ES7000491500010512345678");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(put).toHaveBeenCalled());
    expect(post).toHaveBeenCalledWith("/clientes", expect.objectContaining({ nombre: "Frutas del Turia SL", iban: "ES4330580099062712345678" }));
    const [ruta, bancos] = put.mock.calls.find((c) => c[0].endsWith("/bancos")) as [string, { cuentas: Record<string, unknown>[] }];
    expect(ruta).toBe("/sujetos/s9/bancos");
    expect(bancos.cuentas).toEqual([
      expect.objectContaining({ id: "b9", iban: "ES4330580099062712345678", titular: "Juan Turia", predeterminadaCobros: true, predeterminadaPagos: true }),
      expect.objectContaining({ id: null, iban: "ES7000491500010512345678", predeterminadaCobros: false, predeterminadaPagos: false }),
    ]);
  });

  it("un alta con un NIF que ya tiene cuentas las muestra y la ficha nueva no quita ninguna", async () => {
    identificacion = {
      valido: true, mensaje: null, tipoPersona: "Juridica", tipoIdentificador: "Nif", identificador: "A58818501", paisEmisor: "ES",
      sujeto: { id: "s1", nombreCompleto: "Mercados Levante SA" }, roles: FICHAS_S1,
    };
    post.mockResolvedValue({ id: "c9", sujetoId: "s1" });
    montar(<Clientes />);
    await screen.findByText("Mercados Levante SA");
    fireEvent.click(screen.getByText("+ Nuevo cliente"));
    cambiar("Razón social o nombre y apellidos", "Mercados Levante SA");
    cambiar("NIF", "A58818501");
    await screen.findByRole("status");
    fireEvent.click(pestana("Bancos"));
    expect(await screen.findByText("ES70 0049 1500 0105 1234 5678")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar"));

    // Sin tocar Bancos, el alta lleva el IBAN de cobros que ya tenía y no reescribe sus cuentas.
    await waitFor(() => expect(post).toHaveBeenCalledWith("/clientes", expect.objectContaining({ iban: "ES9121000418450200051332" })));
    expect(put.mock.calls.filter((c) => c[0].endsWith("/bancos"))).toEqual([]);
  });

  it("un NIF incorrecto se marca en el campo y no deja guardar", async () => {
    identificacion = { valido: false, mensaje: "El NIF «B12345675» no es válido: revisa la letra o el dígito de control.", tipoPersona: null, tipoIdentificador: null, identificador: "B12345675", paisEmisor: null, sujeto: null, roles: [] };
    montar(<Clientes />);
    await screen.findByText("Mercados Levante SA");
    fireEvent.click(screen.getByText("+ Nuevo cliente"));
    cambiar("Razón social o nombre y apellidos", "Mal Identificado SL");
    cambiar("NIF", "B12345675");

    expect(await screen.findByText(/no es válido/)).toBeInTheDocument();
    expect(screen.getByLabelText("NIF")).toHaveAttribute("aria-invalid", "true");
    expect(within(pestana("Datos")).getByLabelText("con errores")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("no es válido");
    expect(post).not.toHaveBeenCalled();
  });

  it("avisa si el NIF ya está en otras fichas y ofrece su razón social", async () => {
    identificacion = {
      valido: true, mensaje: null, tipoPersona: "Juridica", tipoIdentificador: "Nif", identificador: "A58818501", paisEmisor: "ES",
      sujeto: { id: "s1", nombreCompleto: "Mercados Levante SA" },
      roles: [
        { rol: "cliente", id: "c1", codigo: "12", nombre: "Mercados Levante SA", nombreComercial: "Plataforma Norte", activo: true },
        { rol: "proveedor", id: "p1", codigo: "3", nombre: "Mercados Levante SA", nombreComercial: null, activo: true },
      ],
    };
    montar(<Clientes />);
    await screen.findByText("Mercados Levante SA");
    fireEvent.click(screen.getByText("+ Nuevo cliente"));
    cambiar("Razón social o nombre y apellidos", "Mercados Levante");
    cambiar("NIF", "A58818501");

    const aviso = await screen.findByRole("status");
    expect(aviso).toHaveTextContent("Este NIF ya está en cliente 12 (Plataforma Norte), proveedor 3");
    fireEvent.click(within(aviso).getByText("Usar «Mercados Levante SA»"));
    expect((screen.getByLabelText("Razón social o nombre y apellidos") as HTMLInputElement).value).toBe("Mercados Levante SA");

    cambiar("Nombre comercial", "Plataforma Sur");
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/clientes", expect.objectContaining({ nombre: "Mercados Levante SA", nombreComercial: "Plataforma Sur", nifFiscal: "A58818501" })));
  });

  it("si el servidor rechaza una cuenta, salta a la pestaña Bancos y la abre, sin guardar la ficha", async () => {
    put.mockImplementation((ruta: string) =>
      ruta.endsWith("/bancos")
        ? Promise.reject(new Error("Cuenta ES91 2100 0418 4502 0005 1332: el BIC «CAIX» no es válido: debe tener 8 u 11 caracteres."))
        : Promise.resolve({}),
    );
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Bancos"));
    const fila = (await screen.findAllByText("ES91 2100 0418 4502 0005 1332"))[0].closest("tr") as HTMLElement;
    fireEvent.click(within(fila).getByText("Editar"));
    cambiar("BIC / SWIFT", "CAIX");
    fireEvent.click(within(fila).getByText("Cerrar"));
    fireEvent.click(pestana("Datos"));
    fireEvent.click(screen.getByText("Guardar"));

    expect(await screen.findByRole("alert")).toHaveTextContent("el BIC «CAIX» no es válido");
    expect(pestana("Bancos")).toHaveAttribute("aria-selected", "true");
    expect(screen.getByText("Editando la cuenta ES91 2100 0418 4502 0005 1332")).toBeInTheDocument();
    expect(put.mock.calls.map((c) => c[0])).toEqual(["/sujetos/s1/bancos"]);
  });

  it("un IBAN mal escrito se marca al salir del campo y no deja guardar", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Bar La Plaza"));
    fireEvent.click(pestana("Bancos"));
    expect(await screen.findByText(/Sin cuentas: sus recibos no se pueden domiciliar/)).toBeInTheDocument();
    fireEvent.click(screen.getByText("+ Añadir cuenta"));
    cambiar("IBAN", "ES76 2100 0418 4502 0005 1332");
    fireEvent.blur(screen.getByLabelText("IBAN"));
    await waitFor(() => expect(screen.getByLabelText("IBAN")).toHaveAttribute("aria-invalid", "true"));
    expect(screen.getByText("IBAN erróneo")).toBeInTheDocument();
    // La primera cuenta de un cliente queda como predeterminada para cobrarle y para pagarle.
    expect(screen.getByLabelText("Predeterminada para cobrarle (domiciliar sus recibos)")).toBeChecked();
    expect(screen.getByLabelText("Predeterminada para pagarle (transferencias y confirming)")).toBeChecked();

    fireEvent.click(pestana("Datos"));
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("El IBAN «ES7621000418450200051332» no es válido");
    expect(pestana("Bancos")).toHaveAttribute("aria-selected", "true");
    expect(put).not.toHaveBeenCalled();
  });

  it("a página completa: pestañas en columna con flechas arriba/abajo; Escape no la cierra y Cancelar vuelve a la lista", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Bar La Plaza"));
    const ficha = screen.getByRole("region", { name: "Bar La Plaza" });
    expect(within(ficha).getByRole("tablist")).toHaveAttribute("aria-orientation", "vertical");
    // La lista no se pinta debajo: la ficha ocupa la pantalla.
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
    fireEvent.keyDown(pestana("Datos"), { key: "ArrowDown" });
    expect(pestana("Contacto")).toHaveAttribute("aria-selected", "true");
    fireEvent.keyDown(pestana("Contacto"), { key: "ArrowUp" });
    fireEvent.keyDown(pestana("Datos"), { key: "ArrowUp" });
    expect(pestana("Notas")).toHaveAttribute("aria-selected", "true");
    // Escape no tira lo escrito por un descuido.
    fireEvent.keyDown(window, { key: "Escape" });
    expect(screen.getByRole("region", { name: "Bar La Plaza" })).toBeInTheDocument();
    fireEvent.click(within(ficha).getByRole("button", { name: "Cancelar" }));
    expect(screen.queryByRole("region")).not.toBeInTheDocument();
    expect(await screen.findByText("Mercados Levante SA")).toBeInTheDocument();
  });

  it("anterior y siguiente recorren las filas que se ven en la lista, con la posición", async () => {
    montar(<Clientes />);
    const filas = (await screen.findAllByRole("row")).slice(1);
    fireEvent.doubleClick(within(filas[0]).getAllByRole("cell")[1]);
    const primera = screen.getByRole("region");
    const nombre = primera.getAttribute("aria-label");
    expect(within(primera).getByText(`1 de ${filas.length}`)).toBeInTheDocument();
    expect(within(primera).getByRole("button", { name: "Registro anterior" })).toBeDisabled();
    fireEvent.click(within(primera).getByRole("button", { name: "Registro siguiente" }));
    await waitFor(() => expect(screen.getByRole("region")).not.toHaveAttribute("aria-label", nombre!));
    expect(within(screen.getByRole("region")).getByText(`2 de ${filas.length}`)).toBeInTheDocument();
    fireEvent.click(within(screen.getByRole("region")).getByRole("button", { name: "Registro anterior" }));
    expect(await screen.findByRole("region", { name: nombre! })).toBeInTheDocument();
  });

  it("el orden y los filtros de la lista marcan el anterior y el siguiente y se conservan al volver de la ficha", async () => {
    montar(<Clientes />);
    await screen.findByText("Bar La Plaza");
    const razon = screen.getByRole("columnheader", { name: /Razón social/ });
    fireEvent.click(within(razon).getByRole("button"));
    expect(razon).toHaveAttribute("aria-sort", "ascending");
    fireEvent.doubleClick(screen.getByText("Bar La Plaza"));
    expect(within(screen.getByRole("region", { name: "Bar La Plaza" })).getByText("1 de 2")).toBeInTheDocument();
    fireEvent.click(within(screen.getByRole("region")).getByRole("button", { name: "Registro siguiente" }));
    expect(await screen.findByRole("region", { name: "Plataforma Norte" })).toBeInTheDocument();
    fireEvent.click(within(screen.getByRole("region")).getByRole("button", { name: "Cancelar" }));

    expect(await screen.findByRole("columnheader", { name: /Razón social/ })).toHaveAttribute("aria-sort", "ascending");
    fireEvent.click(screen.getByRole("button", { name: "Filtrar" }));
    fireEvent.change(screen.getByLabelText("Filtrar Población"), { target: { value: "valen" } });
    expect(screen.getByText("1 de 2 clientes")).toBeInTheDocument();
    fireEvent.doubleClick(screen.getByText("Mercados Levante SA"));
    // Con el filtro solo se ve este: no hay anterior ni siguiente.
    expect(within(screen.getByRole("region", { name: "Plataforma Norte" })).queryByRole("button", { name: "Registro siguiente" })).not.toBeInTheDocument();
    fireEvent.click(within(screen.getByRole("region")).getByRole("button", { name: "Cancelar" }));
    expect(await screen.findByLabelText("Filtrar Población")).toHaveValue("valen");
    expect(screen.queryByText("Bar La Plaza")).not.toBeInTheDocument();
  });

  it("Ctrl S guarda la ficha abierta", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Bar La Plaza"));
    fireEvent.keyDown(window, { key: "s", ctrlKey: true });
    await waitFor(() => expect(put).toHaveBeenCalledWith(expect.stringMatching(/^\/clientes\//), expect.anything()));
  });
});

describe("Condiciones de venta, notas y cliente potencial (T3a)", () => {
  it("la pestaña Comercial muestra pronto pago, portes e Incoterm, y Notas las observaciones", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));

    fireEvent.click(pestana("Comercial"));
    expect((screen.getByLabelText("Dto. pronto pago (%)") as HTMLInputElement).value).toBe("2");
    expect((screen.getByLabelText("Portes") as HTMLSelectElement).value).toBe("Debidos");
    expect((screen.getByLabelText("Incoterm") as HTMLSelectElement).value).toBe("FCA");
    expect(screen.getByRole("option", { name: "FCA · Franco transportista" })).toBeInTheDocument();

    fireEvent.click(pestana("Notas"));
    expect((screen.getByLabelText("Observaciones internas") as HTMLTextAreaElement).value).toBe("Pide siempre certificado de origen.");
    expect((screen.getByLabelText("Observaciones para sus pedidos y facturas") as HTMLTextAreaElement).value).toBe("Descargar en muelle 3.");
  });

  it("guarda las condiciones cambiadas y las notas con sus saltos de línea", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Comercial"));
    cambiar("Dto. pronto pago (%)", "1,5");
    cambiar("Portes", "Pagados");
    cambiar("Incoterm", "");
    fireEvent.click(pestana("Notas"));
    cambiar("Observaciones internas", "Línea 1\nLínea 2");
    cambiar("Observaciones para sus pedidos y facturas", "   ");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(put).toHaveBeenCalled());
    const [, cuerpo] = put.mock.calls[0] as [string, Record<string, unknown>];
    expect(cuerpo).toMatchObject({
      descuentoProntoPago: 1.5, portes: "Pagados", incoterm: null, observaciones: "Línea 1\nLínea 2", observacionesDocumentos: null,
    });
  });

  it("un pronto pago fuera de 0–100 no se envía y lleva a la pestaña Comercial", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Comercial"));
    cambiar("Dto. pronto pago (%)", "120");
    fireEvent.click(pestana("Datos"));
    fireEvent.click(screen.getByText("Guardar"));

    expect(await screen.findByRole("alert")).toHaveTextContent("El descuento por pronto pago va de 0 a 100 %.");
    expect(pestana("Comercial")).toHaveAttribute("aria-selected", "true");
    expect(put).not.toHaveBeenCalled();
  });

  it("si el servidor rechaza el Incoterm, salta a Comercial; si son las observaciones, a Notas", async () => {
    put.mockRejectedValueOnce(new Error("«DAT» no es un Incoterm 2020: usa EXW, FCA."));
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("no es un Incoterm 2020");
    expect(pestana("Comercial")).toHaveAttribute("aria-selected", "true");

    put.mockRejectedValueOnce(new Error("Las observaciones admiten hasta 2000 caracteres."));
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(pestana("Notas")).toHaveAttribute("aria-selected", "true"));
  });

  it("el cliente potencial se marca en la lista, en la ficha y se puede convertir", async () => {
    montar(<Clientes />);
    const fila = (await screen.findByText("Bar La Plaza")).closest("tr")!;
    expect(within(fila).getByText("Potencial")).toBeInTheDocument();

    fireEvent.doubleClick(screen.getByText("Bar La Plaza"));
    const casilla = screen.getByLabelText(/Cliente potencial/) as HTMLInputElement;
    expect(casilla.checked).toBe(true);
    expect(within(screen.getByRole("region")).getByText("Potencial")).toBeInTheDocument();

    fireEvent.click(casilla);
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/clientes/c2", expect.objectContaining({ esPotencial: false })));
  });
});

describe("Ficha de cliente: pestaña Fiscal (T3b)", () => {
  it("muestra el régimen de IVA y la exclusión del 347, y los guarda", async () => {
    get.mockImplementation((r: string) => (r === "/clientes"
      ? Promise.resolve([{ ...CLIENTE, regimenIva: "Exportacion", excluirModelo347: true }, OTRO])
      : respuesta(r)));
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Fiscal"));
    expect((screen.getByLabelText("Régimen de IVA") as HTMLSelectElement).value).toBe("Exportacion");
    const excluir = screen.getByLabelText("Excluir del modelo 347") as HTMLInputElement;
    expect(excluir.checked).toBe(true);
    const opciones = Array.from((screen.getByLabelText("Régimen de IVA") as HTMLSelectElement).options).map((o) => o.value);
    expect(opciones).toEqual(["General", "Intracomunitario", "Exportacion", "Exento", "InversionSujetoPasivo"]);

    cambiar("Régimen de IVA", "Intracomunitario");
    fireEvent.click(excluir);
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/clientes/c1", expect.objectContaining({ regimenIva: "Intracomunitario", excluirModelo347: false })));
  });

  it("si el servidor rechaza el régimen o un DIR3, la ficha salta a Fiscal", async () => {
    put.mockRejectedValueOnce(new Error("Para venderle como intracomunitario el cliente necesita NIF-IVA y estar en otro país de la UE."));
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("necesita NIF-IVA");
    expect(pestana("Fiscal")).toHaveAttribute("aria-selected", "true");

    fireEvent.click(pestana("Datos"));
    put.mockRejectedValueOnce(new Error("La exportación es para clientes de fuera de la UE o de Canarias, Ceuta o Melilla: revisa el país o el código postal."));
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(pestana("Fiscal")).toHaveAttribute("aria-selected", "true"));

    fireEvent.click(pestana("Datos"));
    put.mockRejectedValueOnce(new Error("El código DIR3 de la oficina contable «X1» no es válido: son 9 caracteres, una letra y ocho letras o cifras (p. ej. L01280796)."));
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(pestana("Fiscal")).toHaveAttribute("aria-selected", "true"));
  });

  it("los DIR3 admiten como mucho 9 caracteres", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Bar La Plaza"));
    fireEvent.click(pestana("Fiscal"));
    fireEvent.click(screen.getByLabelText("Administración pública (factura electrónica por FACe)"));
    for (const etiqueta of ["DIR3 oficina contable", "DIR3 órgano gestor", "DIR3 unidad tramitadora"]) {
      expect(screen.getByLabelText(etiqueta)).toHaveAttribute("maxLength", "9");
    }
  });
});

describe("Mandatos SEPA en la pestaña Bancos del cliente (T4b)", () => {
  const abrirBancos = async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Bancos"));
    await screen.findByText("CaixaBank");
  };

  it("da de alta un mandato B2B en la cuenta elegida y recarga la lista", async () => {
    mandatosS1 = [];
    await abrirBancos();
    expect(await screen.findByText("Sin mandatos en esta empresa: sus recibos no se pueden remesar por SEPA.")).toBeInTheDocument();
    fireEvent.click(screen.getByText("+ Nuevo mandato"));
    cambiar("Cuenta de cargo", "b2");
    cambiar("Esquema", "B2B");
    cambiar("Fecha de firma", "2025-03-01");
    post.mockResolvedValue({ ...MANDATO, id: "m2" });
    fireEvent.click(screen.getByText("Dar de alta el mandato"));

    await waitFor(() => expect(post).toHaveBeenCalledWith("/sujetos/s1/mandatos", {
      referencia: null, cuentaId: "b2", esquema: "B2B", tipo: "Recurrente", fechaFirma: "2025-03-01", notas: null,
    }));
    await waitFor(() => expect(get.mock.calls.filter((c) => c[0] === "/sujetos/s1/mandatos").length).toBeGreaterThanOrEqual(2));
    expect(screen.queryByText("Nuevo mandato SEPA")).not.toBeInTheDocument();
  });

  it("revisa la referencia antes de enviarla y muestra el error del servidor en el editor", async () => {
    await abrirBancos();
    fireEvent.click(screen.getByText("+ Nuevo mandato"));
    cambiar("Referencia (vacía: NIF y número)", "MND_1");
    fireEvent.click(screen.getByText("Dar de alta el mandato"));
    expect(await screen.findByText(/solo admite letras sin acentos/)).toBeInTheDocument();
    expect(post).not.toHaveBeenCalled();

    cambiar("Referencia (vacía: NIF y número)", "MND-12");
    post.mockRejectedValue(new Error("Ya hay un mandato con la referencia MND-12 en esta empresa."));
    fireEvent.click(screen.getByText("Dar de alta el mandato"));
    expect(await screen.findByText("Ya hay un mandato con la referencia MND-12 en esta empresa.")).toBeInTheDocument();
  });

  it("imprime el mandato para firmarlo", async () => {
    Object.defineProperty(URL, "createObjectURL", { value: vi.fn(() => "blob:x"), configurable: true });
    Object.defineProperty(URL, "revokeObjectURL", { value: vi.fn(), configurable: true });
    archivo.mockResolvedValue(new Blob(["%PDF"]));
    await abrirBancos();
    fireEvent.click(await screen.findByLabelText("Imprimir el mandato MND-12"));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/sujetos/mandatos/m1/pdf"));
  });

  it("uno ya presentado no cambia de esquema, avisa de la modificación y se da de baja con su motivo", async () => {
    mandatosS1 = [PRESENTADO];
    await abrirBancos();
    fireEvent.click(within((await screen.findByText("MND-12B")).closest("tr") as HTMLElement).getByText("Editar"));
    expect(screen.getByLabelText("Esquema")).toBeDisabled();
    expect(screen.getByLabelText("Tipo de pago")).toBeDisabled();
    expect(screen.getByText("El próximo adeudo comunicará al banco la referencia anterior (MND-12).")).toBeInTheDocument();
    expect(screen.queryByText("Eliminar")).not.toBeInTheDocument();

    fireEvent.click(screen.getByText("Dar de baja"));
    cambiar("Motivo de la baja", "Revocado por el cliente");
    post.mockResolvedValue({ ...PRESENTADO, estado: "Baja", fechaBaja: "2026-12-20" });
    fireEvent.click(screen.getByText("Confirmar baja"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/sujetos/mandatos/m1/baja", { motivo: "Revocado por el cliente" }));
  });

  it("un cambio en el mandato sin guardar se guarda con la ficha", async () => {
    await abrirBancos();
    fireEvent.click(within((await screen.findByText("MND-12")).closest("tr") as HTMLElement).getByText("Editar"));
    cambiar("Fecha de firma", "2026-01-20");
    cambiar("Notas", "Firmado en la feria");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(put).toHaveBeenCalledWith("/sujetos/mandatos/m1", {
      referencia: "MND-12", cuentaId: "b1", esquema: "Core", tipo: "Recurrente", fechaFirma: "2026-01-20", notas: "Firmado en la feria",
    }));
    expect(put).toHaveBeenCalledWith("/clientes/c1", expect.anything());
  });

  it("elimina un mandato que nunca se presentó, tras confirmarlo", async () => {
    vi.spyOn(window, "confirm").mockReturnValue(true);
    del.mockResolvedValue(undefined);
    await abrirBancos();
    fireEvent.click(within((await screen.findByText("MND-12")).closest("tr") as HTMLElement).getByText("Editar"));
    fireEvent.click(screen.getByText("Eliminar"));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/sujetos/mandatos/m1"));
  });

  it("en un alta, el mandato nuevo se da de alta después de crear el cliente", async () => {
    post.mockResolvedValue({ id: "c9", sujetoId: "s9" });
    montar(<Clientes />);
    await screen.findByText("Mercados Levante SA");
    fireEvent.click(screen.getByText("+ Nuevo cliente"));
    cambiar("Razón social o nombre y apellidos", "Frutas del Turia SL");
    fireEvent.click(pestana("Bancos"));
    fireEvent.click(screen.getByText("+ Nuevo mandato"));
    expect(screen.getByText("Se dará de alta al guardar el cliente, en la cuenta elegida.")).toBeInTheDocument();
    expect(screen.queryByText("Dar de alta el mandato")).not.toBeInTheDocument();
    cambiar("Fecha de firma", "2025-06-01");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(post).toHaveBeenCalledWith("/sujetos/s9/mandatos", expect.objectContaining({ cuentaId: null, esquema: "Core", fechaFirma: "2025-06-01" })));
    const rutas = post.mock.calls.map((c) => c[0]);
    expect(rutas.indexOf("/clientes")).toBeLessThan(rutas.indexOf("/sujetos/s9/mandatos"));
  });
});

describe("Ficha de proveedor con pestañas", () => {
  it("tiene sus pestañas propias y guarda todos los campos", async () => {
    montar(<Proveedores />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    expect(screen.getAllByRole("tab").map((t) => t.textContent)).toEqual(["Datos", "Contacto", "Personas", "Direcciones", "Compra y pago", "Situación", "Fiscal", "Bancos", "Empresa", "Bloqueos", "Notas"]);

    fireEvent.click(screen.getByLabelText("Acreedor (servicios y gastos)"));
    fireEvent.click(pestana("Compra y pago"));
    expect((screen.getByLabelText("Medio de pago") as HTMLSelectElement).value).toBe("Transferencia");
    cambiar("Medio de pago", "Confirming");
    fireEvent.click(pestana("Bancos"));
    await screen.findByText("ES70 0049 1500 0105 1234 5678");
    fireEvent.click(screen.getByText("+ Añadir cuenta"));
    cambiar("IBAN", "es43 3058 0099 0627 1234 5678");
    fireEvent.blur(screen.getByLabelText("IBAN"));
    await waitFor(() => expect((screen.getByLabelText("Banco") as HTMLInputElement).value).toBe("Cajamar Caja Rural"));
    expect((screen.getByLabelText("BIC / SWIFT") as HTMLInputElement).value).toBe("CCRIES2AXXX");
    expect((screen.getByLabelText("IBAN") as HTMLInputElement).value).toBe("ES43 3058 0099 0627 1234 5678");
    fireEvent.click(screen.getByLabelText("Predeterminada para pagarle (transferencias y confirming)"));
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(put).toHaveBeenCalledTimes(2));
    // Primero las cuentas del sujeto (la nueva pasa a ser la de pagos y la anterior deja de serlo) y después la ficha.
    const [rutaBancos, bancos] = put.mock.calls[0] as [string, { cuentas: Record<string, unknown>[] }];
    expect(rutaBancos).toBe("/sujetos/s1/bancos");
    expect(bancos.cuentas).toEqual([
      expect.objectContaining({ id: "b1", iban: "ES9121000418450200051332", predeterminadaCobros: true, predeterminadaPagos: false }),
      expect.objectContaining({ id: "b2", iban: "ES7000491500010512345678", titular: "Levante Pagos SL", predeterminadaPagos: false }),
      expect.objectContaining({ id: null, iban: "ES4330580099062712345678", entidad: "Cajamar Caja Rural", bic: "CCRIES2AXXX", predeterminadaPagos: true }),
    ]);
    const [ruta, cuerpo] = put.mock.calls[1] as [string, Record<string, unknown>];
    expect(ruta).toBe("/proveedores/p1");
    expect(cuerpo).toMatchObject({ esAcreedor: true, formaPago: "Confirming", nifFiscal: "A58818501" });
    expect(cuerpo).not.toHaveProperty("iban");
    expect(Object.keys(cuerpo)).toHaveLength(32);
  });

  it("guarda las condiciones de compra, las notas y la parte fiscal", async () => {
    montar(<Proveedores />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Compra y pago"));
    cambiar("Dto. pronto pago (%)", "1,5");
    cambiar("Portes", "Debidos");
    expect(screen.getByRole("option", { name: "Debidos (los pagamos nosotros)" })).toBeInTheDocument();
    cambiar("Incoterm", "FCA");
    await screen.findByRole("option", { name: "Transportes Turia" });
    cambiar("Transportista habitual", "tr1");
    cambiar("Plazo de entrega (días)", "7");
    cambiar("Pedido mínimo (€)", "300");
    fireEvent.click(pestana("Fiscal"));
    await screen.findByRole("option", { name: "IVA10 · IVA reducido" });
    // En el régimen general solo se ofrecen tipos españoles (no INTRA ni EXPORT).
    expect(screen.queryByRole("option", { name: /^INTRA/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("option", { name: /^EXPORT/ })).not.toBeInTheDocument();
    cambiar("IVA por defecto en sus gastos", "IVA10");
    fireEvent.click(screen.getByLabelText("Criterio de caja (RECC)"));
    fireEvent.click(screen.getByLabelText("Excluir del modelo 347"));
    fireEvent.click(pestana("Notas"));
    cambiar("Observaciones internas", "Negociado precio 2027");
    cambiar("Observaciones para sus pedidos", "Entregar en muelle 2");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(put).toHaveBeenCalledWith("/proveedores/p1", expect.objectContaining({
      descuentoProntoPago: 1.5, portes: "Debidos", incoterm: "FCA", transportistaHabitualId: "tr1", plazoEntregaDias: 7, pedidoMinimo: 300,
      regimenIva: "General", codigoIvaDefecto: "IVA10", criterioCaja: true, excluirModelo347: true,
      observaciones: "Negociado precio 2027", observacionesDocumentos: "Entregar en muelle 2",
    })));
  });

  it("el régimen de IVA cambia los tipos que se ofrecen, quita el criterio de caja y descarta un IVA que ya no encaja", async () => {
    montar(<Proveedores />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Fiscal"));
    await screen.findByRole("option", { name: "IVA10 · IVA reducido" });
    cambiar("IVA por defecto en sus gastos", "IVA10");
    fireEvent.click(screen.getByLabelText("Criterio de caja (RECC)"));

    cambiar("Régimen de IVA", "Agricultura");
    expect(screen.queryByLabelText("Criterio de caja (RECC)")).not.toBeInTheDocument();
    const iva = screen.getByLabelText("IVA por defecto en sus gastos") as HTMLSelectElement;
    expect(iva.value).toBe("");
    expect(Array.from(iva.options).map((o) => o.textContent)).toEqual([
      "El de su régimen (REAGP12)", "REAGP105 · REAGP ganadería y pesca", "REAGP12 · REAGP agrícola",
    ]);
    cambiar("IVA por defecto en sus gastos", "REAGP105");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(put).toHaveBeenCalledWith("/proveedores/p1", expect.objectContaining({
      regimenIva: "Agricultura", codigoIvaDefecto: "REAGP105", criterioCaja: false,
    })));
  });

  it("un plazo de entrega fuera de rango no se envía y lleva a su pestaña", async () => {
    montar(<Proveedores />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Compra y pago"));
    cambiar("Plazo de entrega (días)", "400");
    fireEvent.click(pestana("Datos"));
    fireEvent.click(screen.getByText("Guardar"));

    expect(await screen.findByText("El plazo de entrega va de 0 a 365 días.")).toBeInTheDocument();
    expect(pestana("Compra y pago")).toHaveAttribute("aria-selected", "true");
    expect(put).not.toHaveBeenCalledWith("/proveedores/p1", expect.anything());
  });

  it("la lista distingue proveedores y acreedores", async () => {
    montar(<Proveedores />);
    expect(await screen.findByText("Mercados Levante SA")).toBeInTheDocument();
    expect(screen.getByText("Proveedor", { selector: ".pill" })).toBeInTheDocument();
  });

  it("al elegir el tipo de acreedor propone su parte fiscal según el NIF y la guarda", async () => {
    montar(<Proveedores />);
    await screen.findByText("Mercados Levante SA");
    fireEvent.click(screen.getByText("+ Nuevo proveedor"));
    cambiar("Razón social o nombre y apellidos", "Laura Gómez Asesora");
    cambiar("NIF", "12345678Z");
    expect(screen.queryByLabelText("Tipo de acreedor")).not.toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("Acreedor (servicios y gastos)"));
    cambiar("Tipo de acreedor", "Profesional");

    expect(screen.getByRole("status")).toHaveTextContent(
      "Propuesto en Fiscal: Retención del 15 % (G01) · IVA general. Su gasto suele ir a la cuenta 623.",
    );
    fireEvent.click(pestana("Fiscal"));
    expect((screen.getByLabelText("Retención IRPF por defecto (%)") as HTMLInputElement).value).toBe("15");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(post).toHaveBeenCalledWith("/proveedores", expect.anything()));
    const [, cuerpo] = post.mock.calls.find(([r]) => r === "/proveedores") as [string, Record<string, unknown>];
    expect(cuerpo).toMatchObject({ esAcreedor: true, tipoAcreedor: "Profesional", porcentajeIrpfDefecto: 15, claveRetencion: "G01", regimenIva: "General" });
  });

  it("a una sociedad no le propone retención; un seguro va exento; si deja de ser acreedor se quita el tipo", async () => {
    montar(<Proveedores />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(screen.getByLabelText("Acreedor (servicios y gastos)"));
    cambiar("Tipo de acreedor", "Profesional");
    expect(screen.getByRole("status")).toHaveTextContent("Sin retención · IVA general");
    cambiar("Tipo de acreedor", "Aseguradora");
    expect(screen.getByRole("status")).toHaveTextContent("Sin retención · exento de IVA");
    fireEvent.click(pestana("Fiscal"));
    expect((screen.getByLabelText("Régimen de IVA") as HTMLSelectElement).value).toBe("Exento");

    fireEvent.click(pestana("Datos"));
    fireEvent.click(screen.getByLabelText("Acreedor (servicios y gastos)"));
    expect(screen.queryByLabelText("Tipo de acreedor")).not.toBeInTheDocument();
    expect(screen.queryByRole("status")).not.toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(put).toHaveBeenCalledWith("/proveedores/p1", expect.anything()));
    const [, cuerpo] = put.mock.calls.find(([r]) => r === "/proveedores/p1") as [string, Record<string, unknown>];
    expect(cuerpo).toMatchObject({ esAcreedor: false, tipoAcreedor: null, regimenIva: "Exento" });
  });

  it("la lista de acreedores filtra por clase y por tipo, y da de alta acreedores", async () => {
    const LOCAL = { ...PROVEEDOR, id: "p2", codigo: "4", nombre: "Locales Centro SL", nifFiscal: "B12345674", esAcreedor: true, tipoAcreedor: "Arrendador", sujetoId: "s2" };
    const LUZ = { ...PROVEEDOR, id: "p3", codigo: "5", nombre: "Eléctrica del Turia", nifFiscal: null, esAcreedor: true, tipoAcreedor: "Suministros", sujetoId: null };
    get.mockImplementation((ruta: string) => (ruta === "/proveedores" ? Promise.resolve([PROVEEDOR, LOCAL, LUZ]) : respuesta(ruta)));
    montar(<Proveedores clase="acreedor" />);

    expect(await screen.findByRole("heading", { name: "Acreedores" })).toBeInTheDocument();
    expect(await screen.findByText("Locales Centro SL")).toBeInTheDocument();
    expect(screen.queryByText("Mercados Levante SA")).not.toBeInTheDocument();
    expect(await screen.findByText("Acreedor · Arrendador de inmueble")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Acreedores 2" })).toHaveAttribute("aria-pressed", "true");

    cambiar("Filtrar por tipo de acreedor", "Suministros");
    expect(screen.getByText("Eléctrica del Turia")).toBeInTheDocument();
    expect(screen.queryByText("Locales Centro SL")).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Proveedores 1" }));
    expect(screen.getByText("Mercados Levante SA")).toBeInTheDocument();
    expect(screen.queryByText("Eléctrica del Turia")).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Filtrar por tipo de acreedor")).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Todos 3" }));
    expect(screen.getByText("Locales Centro SL")).toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: "Acreedores 2" }));
    fireEvent.click(screen.getByText("+ Nuevo acreedor"));
    expect(screen.getByLabelText("Acreedor (servicios y gastos)")).toBeChecked();
    expect(screen.getByLabelText("Tipo de acreedor")).toBeInTheDocument();
  });
});

describe("Contacto del tercero (común a las fichas del mismo NIF)", () => {
  const ultimoPutContacto = () => {
    const llamada = put.mock.calls.find(([ruta]) => String(ruta).endsWith("/contactabilidad")) as [string, Record<string, unknown>] | undefined;
    return llamada;
  };

  it("muestra teléfonos, emails, personas y direcciones del sujeto, y avisa de que es común", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Contacto"));
    await waitFor(() => expect((screen.getByLabelText("Web") as HTMLInputElement).value).toBe("https://levante.es"));
    expect((screen.getByLabelText("Documentos del email 1") as HTMLSelectElement).value).toBe("Facturas");
    expect(screen.getByRole("note")).toHaveTextContent("Común a todas las fichas de este NIF (proveedor 3)");

    fireEvent.click(pestana("Personas"));
    expect(screen.getByText("Ana Pérez")).toBeInTheDocument();
    expect(screen.getByText("Jefa de compras · Compras")).toBeInTheDocument();
    expect(screen.getByText("Principal")).toBeInTheDocument();

    fireEvent.click(pestana("Direcciones"));
    expect(screen.getByText("Pol. Ind. El Bony 3, 46470 Catarroja (Valencia)")).toBeInTheDocument();
    expect(screen.getByText("Predeterminada")).toBeInTheDocument();
  });

  it("si no se toca el contacto, al guardar solo se guarda la ficha", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Contacto"));
    await waitFor(() => expect((screen.getByLabelText("Teléfono") as HTMLInputElement).value).toBe("963 00 00 00"));
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(screen.queryByRole("region")).not.toBeInTheDocument());
    expect(put).toHaveBeenCalledTimes(1);
    expect(put.mock.calls[0][0]).toBe("/clientes/c1");
  });

  it("guarda en el sujeto lo editado: conserva los ids y añade lo nuevo", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Contacto"));
    await waitFor(() => expect((screen.getByLabelText("Teléfono") as HTMLInputElement).value).toBe("963 00 00 00"));
    cambiar("Móvil", "611 22 33 44");
    fireEvent.click(screen.getByText("+ Añadir email"));
    cambiar("Email 2", "pedidos@levante.es");
    cambiar("Documentos del email 2", "Pedidos");
    cambiar("A quién corresponde el email 2", "Almacén");

    fireEvent.click(pestana("Personas"));
    fireEvent.click(screen.getByText("+ Añadir persona"));
    cambiar("Nombre y apellidos", "Pedro Gil");
    cambiar("Departamento", "Administración");
    fireEvent.click(screen.getByLabelText("Contacto principal"));

    fireEvent.click(pestana("Direcciones"));
    fireEvent.click(screen.getByText("Editar"));
    cambiar("Horario e instrucciones de entrega", "Muelle 3, de 6:00 a 13:00");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(ultimoPutContacto()).toBeDefined());
    const [ruta, cuerpo] = ultimoPutContacto()!;
    expect(ruta).toBe("/sujetos/s1/contactabilidad");
    expect(put.mock.calls[0][0]).toBe("/clientes/c1");
    expect(cuerpo).toMatchObject({
      telefono: "963 00 00 00", movil: "611 22 33 44", web: "https://levante.es",
      emails: [
        { id: "e1", email: "facturas@levante.es", uso: "Facturas", descripcion: "Administración" },
        { id: null, email: "pedidos@levante.es", uso: "Pedidos", descripcion: "Almacén" },
      ],
      contactos: [
        { id: "k1", nombre: "Ana Pérez", principal: false },
        { id: null, nombre: "Pedro Gil", departamento: "Administración", principal: true },
      ],
      direcciones: [{ id: "d1", uso: "Envio", calle: "Pol. Ind. El Bony 3", observaciones: "Muelle 3, de 6:00 a 13:00", predeterminada: true }],
    });
  });

  it("una persona sin nombre no deja guardar y lleva a su pestaña", async () => {
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Bar La Plaza"));
    fireEvent.click(pestana("Personas"));
    expect(screen.getByText("Aún no hay personas de contacto.")).toBeInTheDocument();
    fireEvent.click(screen.getByText("+ Añadir persona"));
    fireEvent.click(pestana("Bancos"));
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("Persona de contacto: el nombre es obligatorio.");
    expect(pestana("Personas")).toHaveAttribute("aria-selected", "true");
    expect(screen.getByLabelText("Nombre y apellidos")).toBeInTheDocument();
    expect(put).not.toHaveBeenCalled();
  });

  it("si el servidor rechaza un email de una persona, la ficha sigue abierta en Personas", async () => {
    put.mockImplementation((ruta: string) =>
      ruta.endsWith("/contactabilidad")
        ? Promise.reject(new Error("Persona de contacto «Luis»: el email «luis@» no es válido: debe ser del tipo nombre@dominio.es."))
        : Promise.resolve({}),
    );
    montar(<Clientes />);
    fireEvent.doubleClick(await screen.findByText("Bar La Plaza"));
    fireEvent.click(pestana("Personas"));
    fireEvent.click(screen.getByText("+ Añadir persona"));
    cambiar("Nombre y apellidos", "Luis");
    cambiar("Email", "luis@");
    fireEvent.click(pestana("Datos"));
    fireEvent.click(screen.getByText("Guardar"));

    expect(await screen.findByRole("alert")).toHaveTextContent("el email «luis@» no es válido");
    expect(pestana("Personas")).toHaveAttribute("aria-selected", "true");
    expect(screen.getByRole("region")).toBeInTheDocument();
    // Se abre el editor de esa persona, con lo que se había escrito, para corregirlo.
    expect((screen.getByLabelText("Email") as HTMLInputElement).value).toBe("luis@");
    expect(put.mock.calls.map(([r]) => r)).toEqual(["/clientes/c2", "/sujetos/s2/contactabilidad"]);
  });

  it("un alta con un NIF que ya existe carga su contacto y añade lo nuevo sin borrar lo que tenía", async () => {
    identificacion = {
      valido: true, mensaje: null, tipoPersona: "Juridica", tipoIdentificador: "Nif", identificador: "A58818501", paisEmisor: "ES",
      sujeto: { id: "s1", nombreCompleto: "Mercados Levante SA" }, roles: FICHAS_S1,
    };
    post.mockResolvedValue({ id: "c9", sujetoId: "s1" });
    montar(<Clientes />);
    await screen.findByText("Mercados Levante SA");
    fireEvent.click(screen.getByText("+ Nuevo cliente"));
    cambiar("Razón social o nombre y apellidos", "Mercados Levante SA");
    cambiar("NIF", "A58818501");
    await screen.findByRole("status");

    fireEvent.click(pestana("Contacto"));
    await waitFor(() => expect((screen.getByLabelText("Teléfono") as HTMLInputElement).value).toBe("963 00 00 00"));
    expect(screen.getByRole("note")).toHaveTextContent("cliente 12 (Plataforma Norte), proveedor 3");

    fireEvent.click(pestana("Direcciones"));
    fireEvent.click(screen.getByText("+ Añadir dirección"));
    cambiar("Nombre de la dirección", "Tienda centro");
    cambiar("Calle y número", "C/ Colón 4");
    cambiar("Código postal", "46004");
    cambiar("Población", "Valencia");
    expect((screen.getByLabelText("Provincia") as HTMLInputElement).value).toBe("Valencia/València");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(ultimoPutContacto()).toBeDefined());
    const [ruta, cuerpo] = ultimoPutContacto()!;
    expect(ruta).toBe("/sujetos/s1/contactabilidad");
    expect(cuerpo.emails).toEqual([{ id: "e1", email: "facturas@levante.es", uso: "Facturas", descripcion: "Administración" }]);
    expect(cuerpo.direcciones).toMatchObject([
      { id: "d1", predeterminada: true },
      { id: null, uso: "Envio", nombre: "Tienda centro", calle: "C/ Colón 4", codigoPostal: "46004", provincia: "Valencia/València", predeterminada: false },
    ]);
  });

  it("el código postal rellena la provincia del domicilio", async () => {
    montar(<Clientes />);
    await screen.findByText("Mercados Levante SA");
    fireEvent.click(screen.getByText("+ Nuevo cliente"));
    cambiar("Código postal", "04001");
    expect((screen.getByLabelText("Provincia") as HTMLInputElement).value).toBe("Almería");
  });

  it("en el proveedor el contacto también es el del sujeto", async () => {
    montar(<Proveedores />);
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    fireEvent.click(pestana("Contacto"));
    await waitFor(() => expect((screen.getByLabelText("Teléfono") as HTMLInputElement).value).toBe("963 00 00 00"));
    expect(screen.getByRole("note")).toHaveTextContent("Común a todas las fichas de este NIF (cliente 12 (Plataforma Norte))");
    cambiar("Fax", "963 00 00 01");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(ultimoPutContacto()).toBeDefined());
    expect(put.mock.calls[0][0]).toBe("/proveedores/p1");
    expect(ultimoPutContacto()![1]).toMatchObject({ telefono: "963 00 00 00", fax: "963 00 00 01", contactos: [{ id: "k1" }] });
  });
});
