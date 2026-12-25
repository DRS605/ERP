import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";

// T5c: la ficha React lleva todo lo que guardaba la clásica: subcuenta contable, campos personalizados y
// los campos de serie que la empresa exige.
const { get, post, put, del, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
const permisos = vi.hoisted(() => ({ lista: ["contabilidad.leer", "contabilidad.gestionar"] as string[] }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => permisos.lista.includes(p), token: "t", usuario: null, empresa: null } }));

import { FichaCliente } from "./FichaCliente";
import { FichaProveedor } from "./FichaProveedor";
import type { Cliente, Proveedor } from "../lib/tipos";

const CLIENTE = {
  id: "c1", codigo: "12", nombre: "Mercados Levante SA", nombreComercial: null, nifFiscal: "A58818501", nifIva: null, email: "compras@levante.es",
  calle: "", codigoPostal: "", poblacion: "Valencia", provincia: "", pais: "ES", porcentajeIrpfDefecto: 0, activo: true, recargoEquivalencia: false,
  iban: null, tipo: null, formaPagoDefectoId: null, limiteRiesgo: null, esAdministracionPublica: false, dir3OficinaContable: null, dir3OrganoGestor: null,
  dir3UnidadTramitadora: null, actividadNegocioId: null, comercialId: null, tarifaId: null, zonaRepartoId: null, transportistaHabitualId: null,
  sujetoId: "s1", esPotencial: false, descuentoProntoPago: 0, portes: "NoAplica", incoterm: null, observaciones: null, observacionesDocumentos: null,
  regimenIva: "General", excluirModelo347: false,
} as unknown as Cliente;

const PROVEEDOR = {
  id: "p1", codigo: "3", nombre: "Talleres Turia SL", nombreComercial: null, nifFiscal: "B12345674", nifIva: null, email: null, calle: "", codigoPostal: "",
  poblacion: "Valencia", provincia: "", pais: "ES", porcentajeIrpfDefecto: 0, claveRetencion: null, activo: true, esAcreedor: false, tipoAcreedor: null,
  formaPago: "Transferencia", formaPagoDefectoId: null, limiteRiesgo: null, iban: null, tipo: null, actividadNegocioId: null, sujetoId: "s2",
  descuentoProntoPago: 0, portes: "NoAplica", incoterm: null, transportistaHabitualId: null, plazoEntregaDias: null, pedidoMinimo: null,
  observacionesDocumentos: null, observaciones: null, regimenIva: "General", codigoIvaDefecto: null, criterioCaja: false, excluirModelo347: false,
} as unknown as Proveedor;

/** Contabilidad de la empresa en la prueba: simple o completa, y las subcuentas ya asignadas por tercero. */
let modoCompleto = true;
let asignadas: Record<string, string> = {};
let siguientes: Record<string, string> = { Cliente: "43000015", Proveedor: "40000008", Acreedor: "41000002" };
let campos: unknown[] = [];
let estandar: unknown[] = [];

function respuesta(ruta: string) {
  const [camino, consulta = ""] = ruta.split("?");
  const q = new URLSearchParams(consulta);
  if (camino === "/contabilidad/subcuenta-siguiente") {
    const tipo = q.get("tipo")!;
    const raiz = { Cliente: "430", Proveedor: "400", Acreedor: "410" }[tipo]!;
    return Promise.resolve(modoCompleto ? { tipo, terceroId: "00000000-0000-0000-0000-000000000000", cuentaCodigo: siguientes[tipo], individual: true } : { tipo, terceroId: "", cuentaCodigo: raiz, individual: false });
  }
  if (camino === "/contabilidad/subcuenta") {
    const id = q.get("terceroId")!;
    return Promise.resolve(asignadas[id] ? { tipo: q.get("tipo"), terceroId: id, cuentaCodigo: asignadas[id], individual: true } : { tipo: q.get("tipo"), terceroId: id, cuentaCodigo: "430", individual: false });
  }
  if (camino.startsWith("/personalizacion/valores/") || camino === "/personalizacion/campos") return Promise.resolve(campos);
  if (camino === "/personalizacion/estandar") return Promise.resolve(estandar);
  if (camino.endsWith("/siguiente-codigo")) return Promise.resolve({ codigo: "14" });
  if (camino.startsWith("/formas-pago")) return Promise.resolve([{ id: "fp1", nombre: "Recibo 30 días", activo: true }]);
  if (camino === "/sujetos/identificar") return Promise.resolve(null);
  return Promise.resolve([]);
}

beforeEach(() => {
  modoCompleto = true;
  asignadas = {};
  siguientes = { Cliente: "43000015", Proveedor: "40000008", Acreedor: "41000002" };
  campos = [];
  estandar = [];
  permisos.lista = ["contabilidad.leer", "contabilidad.gestionar"];
  for (const f of [get, post, put, del]) f.mockReset();
  get.mockImplementation(respuesta);
  post.mockImplementation((ruta: string, cuerpo: Record<string, unknown>) =>
    Promise.resolve(ruta === "/clientes" ? { ...CLIENTE, ...cuerpo, id: "c9", sujetoId: "s9" } : ruta === "/proveedores" ? { ...PROVEEDOR, ...cuerpo, id: "p9", sujetoId: "s9" } : {}),
  );
  put.mockImplementation((ruta: string, cuerpo: Record<string, unknown>) => {
    if (ruta === "/contabilidad/subcuenta") {
      const c = cuerpo as { tipo: string; terceroId: string; cuentaPreferida: string | null };
      const codigo = c.cuentaPreferida ?? siguientes[c.tipo];
      asignadas[c.terceroId] = codigo;
      return Promise.resolve({ tipo: c.tipo, terceroId: c.terceroId, cuentaCodigo: codigo, individual: true });
    }
    if (ruta === "/clientes/c1") return Promise.resolve({ ...CLIENTE, ...cuerpo });
    if (ruta === "/proveedores/p1") return Promise.resolve({ ...PROVEEDOR, ...cuerpo });
    return Promise.resolve(null);
  });
});

const pestana = (nombre: string) => screen.getByRole("tab", { name: nombre });
const cambiar = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const subcuenta = () => screen.getByLabelText("Subcuenta contable") as HTMLInputElement;
const llamadas = (f: typeof put, ruta: string) => f.mock.calls.filter(([r]) => r === ruta).map(([, c]) => c as Record<string, unknown>);

function abrirCliente(cliente: Cliente | null = CLIENTE) {
  const guardado = vi.fn();
  render(<FichaCliente cliente={cliente} onCerrar={vi.fn()} onGuardado={guardado} onCambio={vi.fn()} />);
  return guardado;
}

describe("Ficha: subcuenta contable", () => {
  it("enseña la subcuenta del cliente y la cambia al guardar", async () => {
    asignadas = { c1: "43000012" };
    const guardado = abrirCliente();
    fireEvent.click(pestana("Fiscal"));
    await waitFor(() => expect(subcuenta().value).toBe("43000012"));
    expect(subcuenta().readOnly).toBe(false);

    cambiar("Subcuenta contable", "43000099");
    expect(screen.getByText("Cambia de la 43000012 a la 43000099 al guardar. La 43000012 conserva sus apuntes.")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(guardado).toHaveBeenCalledWith(expect.anything(), "Cliente guardado."));
    expect(llamadas(put, "/contabilidad/subcuenta")).toEqual([{ tipo: "Cliente", terceroId: "c1", nombre: "Mercados Levante SA", cuentaPreferida: "43000099" }]);
  });

  it("si no se toca, no la vuelve a asignar", async () => {
    asignadas = { c1: "43000012" };
    const guardado = abrirCliente();
    fireEvent.click(pestana("Fiscal"));
    await waitFor(() => expect(subcuenta().value).toBe("43000012"));
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(guardado).toHaveBeenCalled());
    expect(llamadas(put, "/contabilidad/subcuenta")).toEqual([]);
  });

  it("si cambia la razón social, la subcuenta se renombra con ella", async () => {
    asignadas = { c1: "43000012" };
    const guardado = abrirCliente();
    fireEvent.click(pestana("Fiscal"));
    await waitFor(() => expect(subcuenta().value).toBe("43000012"));
    fireEvent.click(pestana("Datos"));
    cambiar("Razón social o nombre y apellidos", "Mercados Levante SL");
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(guardado).toHaveBeenCalled());
    expect(llamadas(put, "/contabilidad/subcuenta")).toEqual([{ tipo: "Cliente", terceroId: "c1", nombre: "Mercados Levante SL", cuentaPreferida: "43000012" }]);
  });

  it("en un alta propone la siguiente y la asigna (numerada por el servidor) cuando el cliente ya existe", async () => {
    const guardado = abrirCliente(null);
    cambiar("Razón social o nombre y apellidos", "Frutas Albufera SL");
    fireEvent.click(pestana("Fiscal"));
    await waitFor(() => expect(subcuenta().value).toBe("43000015"));
    expect(screen.getByText("Se asigna al guardar.")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(guardado).toHaveBeenCalledWith(expect.anything(), "Cliente dado de alta."));
    expect(llamadas(put, "/contabilidad/subcuenta")).toEqual([{ tipo: "Cliente", terceroId: "c9", nombre: "Frutas Albufera SL", cuentaPreferida: null }]);
  });

  it("en contabilidad simple solo enseña la cuenta común y no asigna nada", async () => {
    modoCompleto = false;
    const guardado = abrirCliente();
    fireEvent.click(pestana("Fiscal"));
    await waitFor(() => expect(subcuenta().value).toBe("430"));
    expect(subcuenta().readOnly).toBe(true);
    expect(screen.getByText("Contabilidad simple: todos los clientes usan la 430.")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(guardado).toHaveBeenCalled());
    expect(llamadas(put, "/contabilidad/subcuenta")).toEqual([]);
  });

  it("quien no gestiona la contabilidad la ve pero no la cambia", async () => {
    permisos.lista = ["contabilidad.leer"];
    asignadas = { c1: "43000012" };
    const guardado = abrirCliente();
    fireEvent.click(pestana("Fiscal"));
    await waitFor(() => expect(subcuenta().value).toBe("43000012"));
    expect(subcuenta().readOnly).toBe(true);
    expect(screen.getByText("Requiere permiso de contabilidad.")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(guardado).toHaveBeenCalled());
    expect(llamadas(put, "/contabilidad/subcuenta")).toEqual([]);
  });

  it("sin acceso a la contabilidad no sale la sección", async () => {
    get.mockImplementation((ruta: string) => (ruta.startsWith("/contabilidad/") ? Promise.reject(new Error("Prohibido")) : respuesta(ruta)));
    abrirCliente();
    fireEvent.click(pestana("Fiscal"));
    await screen.findByLabelText("Régimen de IVA");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/contabilidad/subcuenta-siguiente?tipo=Cliente"));
    expect(screen.queryByText("Contabilidad")).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Subcuenta contable")).not.toBeInTheDocument();
  });

  it("una subcuenta de letras no deja guardar y lleva a Fiscal", async () => {
    const guardado = abrirCliente();
    fireEvent.click(pestana("Fiscal"));
    await waitFor(() => expect(subcuenta().value).toBe("43000015"));
    cambiar("Subcuenta contable", "4300A");
    fireEvent.click(pestana("Datos"));
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("La subcuenta contable solo lleva dígitos.");
    expect(pestana("Fiscal")).toHaveAttribute("aria-selected", "true");
    expect(put).not.toHaveBeenCalled();
    expect(guardado).not.toHaveBeenCalled();
  });

  it("si la subcuenta es de otro tercero, la ficha sigue abierta en Fiscal con el motivo", async () => {
    asignadas = { c1: "43000012" };
    put.mockImplementation((ruta: string, cuerpo: Record<string, unknown>) =>
      ruta === "/contabilidad/subcuenta"
        ? Promise.reject(new Error("La subcuenta 43000001 ya es de otro tercero (Bar La Plaza). Indica otra o deja la que se propone."))
        : Promise.resolve({ ...CLIENTE, ...cuerpo }),
    );
    const guardado = abrirCliente();
    fireEvent.click(pestana("Fiscal"));
    await waitFor(() => expect(subcuenta().value).toBe("43000012"));
    cambiar("Subcuenta contable", "43000001");
    fireEvent.click(pestana("Datos"));
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("ya es de otro tercero (Bar La Plaza)");
    expect(pestana("Fiscal")).toHaveAttribute("aria-selected", "true");
    expect(guardado).not.toHaveBeenCalled();
  });

  it("un proveedor que pasa a acreedor cambia a una subcuenta de la 410", async () => {
    asignadas = { p1: "40000003" };
    const guardado = vi.fn();
    render(<FichaProveedor proveedor={PROVEEDOR} onCerrar={vi.fn()} onGuardado={guardado} onCambio={vi.fn()} />);
    fireEvent.click(pestana("Fiscal"));
    await waitFor(() => expect(subcuenta().value).toBe("40000003"));

    fireEvent.click(pestana("Datos"));
    fireEvent.click(screen.getByLabelText("Acreedor (servicios y gastos)"));
    fireEvent.click(pestana("Fiscal"));
    await waitFor(() => expect(subcuenta().value).toBe("41000002"));
    expect(screen.getByText("Cambia de la 40000003 a la 41000002 al guardar. La 40000003 conserva sus apuntes.")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(guardado).toHaveBeenCalledWith(expect.anything(), "Acreedor guardado."));
    expect(llamadas(put, "/contabilidad/subcuenta")).toEqual([{ tipo: "Acreedor", terceroId: "p1", nombre: "Talleres Turia SL", cuentaPreferida: "41000002" }]);
  });
});

describe("Ficha del proveedor: sus documentos", () => {
  it("guarda la divisa, el idioma y el diseño de sus pedidos", async () => {
    permisos.lista = [...permisos.lista, "impreso.disenar"];
    get.mockImplementation((ruta: string) => ruta === "/disenos-impresos" ? Promise.resolve([{ id: "d1", tipo: "PedidoCompra", nombre: "Sin precios", correcto: true, asignaciones: [] }])
      : ruta === "/divisas/cambios" ? Promise.resolve([{ codigo: "EUR", nombre: "Euro" }, { codigo: "USD", nombre: "Dólar estadounidense" }]) : respuesta(ruta));
    const guardado = vi.fn();
    render(<FichaProveedor proveedor={{ ...PROVEEDOR, divisa: "USD", idioma: "en", pedidoMinimo: 300 }} onCerrar={vi.fn()} onGuardado={guardado} onCambio={vi.fn()} />);
    fireEvent.click(pestana("Compra y pago"));
    expect(screen.getByLabelText("Divisa")).toHaveValue("USD");
    expect(screen.getByLabelText("Pedido mínimo (USD)")).toHaveValue("300");
    expect(screen.getByLabelText("Idioma de los documentos")).toHaveValue("en");
    cambiar("Idioma de los documentos", "fr");
    fireEvent.click(pestana("Empresa"));
    fireEvent.change(within(await screen.findByRole("table", { name: "Diseño de los impresos" })).getByLabelText("Pedidos de compra"), { target: { value: "d1" } });
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(guardado).toHaveBeenCalled());
    expect(llamadas(put, "/proveedores/p1")[0]).toMatchObject({ divisa: "USD", idioma: "fr", pedidoMinimo: 300 });
    expect(llamadas(put, "/disenos-impresos/asignaciones")).toEqual([{ tipo: "PedidoCompra", serieId: null, clienteId: null, proveedorId: "p1", disenoId: "d1", quitar: false }]);
  });

  it("en euros y en español se guarda sin indicar", async () => {
    const guardado = vi.fn();
    render(<FichaProveedor proveedor={{ ...PROVEEDOR, divisa: "USD", idioma: "en" }} onCerrar={vi.fn()} onGuardado={guardado} onCambio={vi.fn()} />);
    fireEvent.click(pestana("Compra y pago"));
    cambiar("Idioma de los documentos", "es");
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(guardado).toHaveBeenCalled());
    expect(llamadas(put, "/proveedores/p1")[0]).toMatchObject({ divisa: "USD", idioma: null });
  });
});

describe("Ficha: campos personalizados", () => {
  const CAMPOS = [
    { id: "f1", clave: "ruta", etiqueta: "Ruta de reparto", tipo: "Texto", obligatorio: false, orden: 1, opciones: [], valor: "R-12" },
    { id: "f2", clave: "calibre", etiqueta: "Calibre preferido", tipo: "Lista", obligatorio: true, orden: 2, opciones: ["Grande", "Mediano"], valor: null },
    { id: "f3", clave: "vip", etiqueta: "Cliente VIP", tipo: "Booleano", obligatorio: false, orden: 3, opciones: [], valor: "true" },
    { id: "f4", clave: "cajas", etiqueta: "Cajas por palé", tipo: "Numero", obligatorio: false, orden: 4, opciones: [], valor: "60" },
  ];

  it("salen en «Datos adicionales» con su valor; el obligatorio vacío no deja guardar", async () => {
    campos = CAMPOS;
    const guardado = abrirCliente();
    fireEvent.click(await screen.findByRole("tab", { name: "Datos adicionales" }));
    expect((screen.getByLabelText("Ruta de reparto") as HTMLInputElement).value).toBe("R-12");
    expect((screen.getByLabelText("Cliente VIP") as HTMLInputElement).checked).toBe(true);
    expect((screen.getByLabelText("Cajas por palé") as HTMLInputElement).value).toBe("60");

    fireEvent.click(pestana("Datos"));
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("El campo «Calibre preferido» es obligatorio.");
    expect(pestana("Datos adicionales")).toHaveAttribute("aria-selected", "true");
    expect(put).not.toHaveBeenCalled();

    cambiar(/Calibre preferido/, "Mediano");
    fireEvent.click(screen.getByLabelText("Cliente VIP"));
    cambiar("Cajas por palé", "72");
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(guardado).toHaveBeenCalled());
    expect(llamadas(put, "/personalizacion/valores/cliente/c1")).toEqual([{ valores: { ruta: "R-12", calibre: "Mediano", vip: "false", cajas: "72" } }]);
    expect(get).toHaveBeenCalledWith("/personalizacion/valores/cliente/c1");
  });

  it("en un alta salen vacíos y se guardan en el proveedor nuevo", async () => {
    campos = [{ id: "f9", clave: "homologado", etiqueta: "Homologado hasta", tipo: "Fecha", obligatorio: false, orden: 1, opciones: [] }];
    const guardado = vi.fn();
    render(<FichaProveedor proveedor={null} onCerrar={vi.fn()} onGuardado={guardado} onCambio={vi.fn()} />);
    cambiar("Razón social o nombre y apellidos", "Envases Sueca SL");
    fireEvent.click(await screen.findByRole("tab", { name: "Datos adicionales" }));
    cambiar("Homologado hasta", "2027-06-30");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(guardado).toHaveBeenCalledWith(expect.anything(), "Proveedor dado de alta."));
    expect(get).toHaveBeenCalledWith("/personalizacion/campos?entidad=proveedor&soloActivos=true");
    expect(llamadas(put, "/personalizacion/valores/proveedor/p9")).toEqual([{ valores: { homologado: "2027-06-30" } }]);
  });

  it("sin campos de la empresa no hay pestaña ni se guarda nada", async () => {
    const guardado = abrirCliente();
    await screen.findByRole("tab", { name: "Fiscal" });
    expect(screen.queryByRole("tab", { name: "Datos adicionales" })).not.toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(guardado).toHaveBeenCalled());
    expect(put.mock.calls.some(([r]) => String(r).startsWith("/personalizacion/"))).toBe(false);
  });
});

describe("Ficha: campos de serie que exige la empresa", () => {
  it("marca los obligatorios y no deja guardar sin el email: lleva a Contacto", async () => {
    estandar = [
      { clave: "nif", etiqueta: "NIF / CIF", obligatorio: true },
      { clave: "email", etiqueta: "Email", obligatorio: true },
      { clave: "tipo", etiqueta: "Tipo (para contabilización)", obligatorio: false },
    ];
    const guardado = vi.fn();
    render(<FichaProveedor proveedor={null} onCerrar={vi.fn()} onGuardado={guardado} onCambio={vi.fn()} />);
    expect(await screen.findByLabelText("NIF *")).toBeInTheDocument();
    expect(screen.getByLabelText("Categoría (tipo de tercero)")).toBeInTheDocument();
    cambiar("Razón social o nombre y apellidos", "Envases Sueca SL");
    cambiar("NIF *", "B12345674");
    fireEvent.click(screen.getByText("Guardar"));

    expect(await screen.findByRole("alert")).toHaveTextContent("El campo «Email» es obligatorio en esta empresa.");
    expect(pestana("Contacto")).toHaveAttribute("aria-selected", "true");
    expect(screen.getByLabelText("Email *")).toBeInTheDocument();
    expect(post).not.toHaveBeenCalled();

    cambiar("Email *", "pedidos@envases-sueca.es");
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(guardado).toHaveBeenCalled());
  });

  it("la forma de pago exigida lleva a su pestaña en el cliente", async () => {
    estandar = [{ clave: "forma_pago", etiqueta: "Forma de pago habitual", obligatorio: true }];
    abrirCliente();
    await waitFor(() => expect(get).toHaveBeenCalledWith("/personalizacion/estandar?entidad=cliente"));
    await new Promise((r) => setTimeout(r, 0));
    fireEvent.click(screen.getByText("Guardar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("El campo «Forma de pago habitual» es obligatorio en esta empresa.");
    expect(pestana("Comercial")).toHaveAttribute("aria-selected", "true");
    expect(screen.getByLabelText("Forma de pago *")).toBeInTheDocument();
  });
});
