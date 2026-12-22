import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { sesion } from "../lib/sesion";
import { cuerpoCondiciones, revisarCondiciones, type FormCondiciones } from "../components/CondicionesEmpresa";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Clientes } from "./Clientes";
import { Proveedores } from "./Proveedores";

// T6c1: pestaña «Empresa» de las fichas de cliente y proveedor (condiciones del tercero en la empresa activa).

function token(permisos: string[]) {
  const carga = btoa(JSON.stringify({ sub: "u1", permiso: permisos })).replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
  return `cabecera.${carga}.firma`;
}
function entrarCon(permisos: string[]) {
  sesion.guardar({
    token: token(permisos),
    usuario: { id: "u1", email: "ana@empresa.es", nombre: "Ana" } as never,
    empresa: { id: "e1", razonSocial: "Frutas del Sur SL" } as never,
  });
}

const CLIENTE = {
  id: "c1", codigo: "12", nombre: "Mercados Levante SA", nombreComercial: null, nifFiscal: "A58818501", poblacion: "Valencia", provincia: "Valencia",
  pais: "ES", porcentajeIrpfDefecto: 0, activo: true, sujetoId: "s1", regimenIva: "General", formaPagoDefectoId: "fp1",
  creadoEn: "2026-03-12T10:00:00Z", actualizadoEn: "2026-11-18T10:00:00Z", fechaBaja: null,
};
const PROVEEDOR = {
  id: "p1", codigo: "3", nombre: "Envases del Turia SL", nombreComercial: null, nifFiscal: "B98765432", poblacion: "Valencia", provincia: "", pais: "ES",
  porcentajeIrpfDefecto: 0, activo: true, esAcreedor: false, tipoAcreedor: null, sujetoId: "s4", regimenIva: "General",
  creadoEn: "2026-02-01T10:00:00Z", actualizadoEn: "2026-02-01T10:00:00Z", fechaBaja: null,
};

const cuenta = (id: string, iban: string, extra: Record<string, unknown> = {}) => ({
  id, iban, ibanFormateado: iban, bic: null, entidad: "CaixaBank", titular: null, predeterminadaCobros: false, predeterminadaPagos: false,
  activa: true, notas: null, esSepa: true, ibanValido: true, ...extra,
});
const CUENTA_A = cuenta("cta1", "ES7921000813610123456789", { predeterminadaCobros: true, predeterminadaPagos: true });
const CUENTA_B = cuenta("cta2", "ES7620770024003102575766", { entidad: "Caixa Popular" });

const FORMAS = [
  { id: "fp1", nombre: "Recibo a 30 días" },
  { id: "fp2", nombre: "Transferencia 60 días" },
];
const BANCOS_PROPIOS = [
  { id: "bp1", alias: "Santander", iban: "ES91 0049 1500 0512 3456 7892", banco: "Santander", predeterminada: true, activa: true },
  { id: "bp2", alias: "Sabadell", iban: "ES80 0081 0216 7300 0123 4567", banco: "Sabadell", predeterminada: false, activa: true },
];
const SERIES = [
  { id: "s-a", tipoDocumento: "Factura", ejercicio: 2026, prefijo: "FV", siguienteNumero: 10 },
  { id: "s-b", tipoDocumento: "Factura", ejercicio: 2026, prefijo: "EXP", siguienteNumero: 1 },
  { id: "s-c", tipoDocumento: "Factura", ejercicio: 2025, prefijo: "EXP", siguienteNumero: 50 },
  { id: "s-d", tipoDocumento: "AlbaranVenta", ejercicio: 2026, prefijo: "AV", siguienteNumero: 1 },
  { id: "s-e", tipoDocumento: "PedidoCompra", ejercicio: 2026, prefijo: "PC", siguienteNumero: 1 },
  { id: "s-f", tipoDocumento: "PedidoCompra", ejercicio: 2026, prefijo: "PCX", siguienteNumero: 1 },
];
const PLAN = [
  { codigo: "600", nombre: "Compras de mercaderías", enPlan: true },
  { codigo: "625", nombre: "Primas de seguros", enPlan: false },
  { codigo: "629", nombre: "Otros servicios", enPlan: true },
  { codigo: "6290001", nombre: "Envases y embalajes", enPlan: true },
];

let condicionesCliente: Record<string, unknown>;
let condicionesProveedor: Record<string, unknown>;
let asignaciones: Record<string, unknown>[];
let cuentas: Record<string, unknown>[];

const sinCondiciones = (terceroId: string, tipo: string) => ({
  terceroId, tipo, formaPagoId: null, diasVencimiento: 0, diasPago: [], cuentaBancariaSujetoId: null, cuentaBancariaEmpresaId: null,
  cuentaGasto: null, personalizadas: false,
});

function respuesta(ruta: string) {
  if (ruta === "/clientes") return Promise.resolve([CLIENTE]);
  if (ruta === "/clientes/c1") return Promise.resolve(CLIENTE);
  if (ruta === "/clientes/riesgos") return Promise.resolve({ clientes: [] });
  if (ruta === "/clientes/c1/condiciones") return Promise.resolve(condicionesCliente);
  if (ruta === "/proveedores") return Promise.resolve([PROVEEDOR]);
  if (ruta === "/proveedores/p1/condiciones") return Promise.resolve(condicionesProveedor);
  if (ruta.startsWith("/formas-pago")) return Promise.resolve(FORMAS);
  if (ruta === "/tesoreria/cuentas-bancarias/opciones") return Promise.resolve(BANCOS_PROPIOS);
  if (ruta === "/series") return Promise.resolve(SERIES);
  if (ruta === "/series/asignaciones") return Promise.resolve(asignaciones);
  if (ruta === "/contabilidad/cuentas-gasto") return Promise.resolve(PLAN);
  if (ruta.startsWith("/sujetos/") && ruta.endsWith("/bancos")) return Promise.resolve({ sujetoId: "s1", cuentas, fichas: [] });
  if (ruta.startsWith("/sujetos/") && ruta.endsWith("/contactabilidad")) return Promise.resolve({ sujetoId: "s1", emails: [], contactos: [], direcciones: [], fichas: [] });
  if (ruta.startsWith("/sujetos/identificar")) return Promise.resolve(null);
  return Promise.resolve([]);
}

const montar = (ui: React.JSX.Element) => render(<ProveedorToast>{ui}</ProveedorToast>);

async function abrir(lista: React.JSX.Element, nombre: string) {
  montar(lista);
  fireEvent.doubleClick(await screen.findByText(nombre));
  const ficha = await screen.findByRole("region", { name: nombre });
  fireEvent.click(within(ficha).getByRole("tab", { name: /^Empresa/ }));
  return ficha;
}
const valor = (ficha: HTMLElement, etiqueta: string) => (within(ficha).getByLabelText(etiqueta) as HTMLInputElement | HTMLSelectElement).value;
const opciones = (ficha: HTMLElement, etiqueta: string) =>
  Array.from((within(ficha).getByLabelText(etiqueta) as HTMLSelectElement).options).map((o) => o.textContent);
const cambiar = (ficha: HTMLElement, etiqueta: string, v: string) => fireEvent.change(within(ficha).getByLabelText(etiqueta), { target: { value: v } });
const guardar = (ficha: HTMLElement) => fireEvent.click(within(ficha).getByRole("button", { name: "Guardar" }));
const putsDe = (ruta: string) => put.mock.calls.filter((c) => c[0] === ruta);

beforeEach(() => {
  get.mockReset();
  post.mockReset();
  put.mockReset();
  del.mockReset();
  condicionesCliente = {
    ...sinCondiciones("c1", "Cliente"), formaPagoId: "fp2", diasVencimiento: 45, diasPago: [10, 25], cuentaBancariaSujetoId: "cta2",
    cuentaBancariaEmpresaId: "bp2", personalizadas: true,
  };
  condicionesProveedor = sinCondiciones("p1", "Proveedor");
  asignaciones = [
    { id: "as1", tipoDocumento: "Factura", ambito: "Cliente", terceroId: "c1", prefijo: "EXP" },
    { id: "as2", tipoDocumento: "Factura", ambito: "Cliente", terceroId: "c9", prefijo: "FV" },
    { id: "as3", tipoDocumento: "Factura", ambito: "Empresa", terceroId: null, prefijo: "FV" },
  ];
  cuentas = [CUENTA_A, CUENTA_B];
  get.mockImplementation(respuesta);
  post.mockResolvedValue({ id: "as9", tipoDocumento: "AlbaranVenta", ambito: "Cliente", terceroId: "c1", prefijo: "AV" });
  put.mockImplementation((ruta: string, cuerpo: Record<string, unknown>) =>
    Promise.resolve(ruta.endsWith("/condiciones") ? { ...cuerpo, personalizadas: true } : {}),
  );
  del.mockResolvedValue({});
  entrarCon(["cliente.leer", "cliente.gestionar", "compra.leer", "gasto.gestionar", "empresa.ajustes", "contabilidad.leer"]);
});
afterEach(() => sesion.limpiar());

describe("Pestaña Empresa de la ficha de cliente", () => {
  it("muestra las condiciones en la empresa activa, con lo que vale si se dejan vacías", async () => {
    const ficha = await abrir(<Clientes />, "Mercados Levante SA");
    expect(within(ficha).getByText("Cobro en Frutas del Sur SL")).toBeInTheDocument();
    await waitFor(() => expect(valor(ficha, "Forma de cobro")).toBe("fp2"));
    expect(opciones(ficha, "Forma de cobro")[0]).toBe("La de la ficha (Recibo a 30 días)");
    expect(valor(ficha, "Días hasta el vencimiento")).toBe("45");
    expect([valor(ficha, "Día 1"), valor(ficha, "Día 2"), valor(ficha, "Día 3")]).toEqual(["10", "25", ""]);
    expect(within(ficha).getByText(/Cada vencimiento pasa al siguiente día 10, 25 del mes/)).toBeInTheDocument();

    await waitFor(() => expect(valor(ficha, "Cuenta del cliente para cobrarle")).toBe("cta2"));
    expect(opciones(ficha, "Cuenta del cliente para cobrarle")).toEqual([
      "La predeterminada (ES79 2100 0813 6101 2345 6789)",
      "ES79 2100 0813 6101 2345 6789 · CaixaBank",
      "ES76 2077 0024 0031 0257 5766 · Caixa Popular",
    ]);
    await waitFor(() => expect(valor(ficha, "Banco propio")).toBe("bp2"));
    expect(opciones(ficha, "Banco propio")[0]).toBe("El que se elija al remesar");
    expect(within(ficha).getByText(/Sus recibos solo se remesan por Sabadell/)).toBeInTheDocument();

    // Series: las de su ámbito y tercero; los prefijos de la empresa sin repetir el de otro ejercicio.
    await waitFor(() => expect(valor(ficha, "Facturas")).toBe("EXP"));
    expect(opciones(ficha, "Facturas")).toEqual(["La de la empresa", "EXP", "FV"]);
    expect(valor(ficha, "Albaranes de venta")).toBe("");
    expect(within(ficha).getByLabelText("Tickets")).toBeInTheDocument();
    expect(within(ficha).queryByLabelText("Pedidos de compra")).not.toBeInTheDocument();
    expect(within(ficha).queryByLabelText("Cuenta de gasto por defecto")).not.toBeInTheDocument();
  });

  it("guarda lo cambiado con la ficha y ajusta las series que han cambiado", async () => {
    const ficha = await abrir(<Clientes />, "Mercados Levante SA");
    await waitFor(() => expect(valor(ficha, "Facturas")).toBe("EXP"));
    cambiar(ficha, "Forma de cobro", "");
    cambiar(ficha, "Días hasta el vencimiento", "30");
    cambiar(ficha, "Día 2", "");
    cambiar(ficha, "Día 3", "5");
    cambiar(ficha, "Cuenta del cliente para cobrarle", "");
    cambiar(ficha, "Banco propio", "bp1");
    cambiar(ficha, "Facturas", "");
    cambiar(ficha, "Albaranes de venta", "AV");
    guardar(ficha);

    await waitFor(() =>
      expect(putsDe("/clientes/c1/condiciones")).toEqual([
        ["/clientes/c1/condiciones", {
          formaPagoId: null, diasVencimiento: 30, diasPago: [10, 5], cuentaBancariaSujetoId: null, cuentaBancariaEmpresaId: "bp1", cuentaGasto: null, tarifaId: null,
        }],
      ]),
    );
    await waitFor(() => expect(del).toHaveBeenCalledWith("/series/asignaciones/as1"));
    expect(post).toHaveBeenCalledWith("/series/asignaciones", { tipoDocumento: "AlbaranVenta", ambito: "Cliente", terceroId: "c1", prefijo: "AV" });
    expect(del).toHaveBeenCalledTimes(1);
    expect(post).toHaveBeenCalledTimes(1);
  });

  it("sin cambios en la pestaña no toca las condiciones ni las series", async () => {
    const ficha = await abrir(<Clientes />, "Mercados Levante SA");
    await waitFor(() => expect(valor(ficha, "Facturas")).toBe("EXP"));
    guardar(ficha);
    await waitFor(() => expect(putsDe("/clientes/c1")).toHaveLength(1));
    await waitFor(() => expect(screen.queryByRole("region", { name: "Mercados Levante SA" })).not.toBeInTheDocument());
    expect(putsDe("/clientes/c1/condiciones")).toEqual([]);
    expect(del).not.toHaveBeenCalled();
    expect(post).not.toHaveBeenCalled();
  });

  it("no guarda un día de cobro fuera del mes y lleva a la pestaña", async () => {
    const ficha = await abrir(<Clientes />, "Mercados Levante SA");
    await waitFor(() => expect(valor(ficha, "Día 1")).toBe("10"));
    cambiar(ficha, "Día 3", "32");
    fireEvent.click(within(ficha).getByRole("tab", { name: /^Datos/ }));
    guardar(ficha);
    expect(await within(ficha).findByText("El día de cobro «32» no es un día del mes (1 a 31).")).toBeInTheDocument();
    expect(within(ficha).getByRole("tab", { name: /^Empresa/ })).toHaveAttribute("aria-selected", "true");
    expect(put).not.toHaveBeenCalled();
  });

  it("avisa si la cuenta elegida ya no está activa y la deja de enviar al guardar otro cambio", async () => {
    cuentas = [CUENTA_A, { ...CUENTA_B, activa: false }];
    const ficha = await abrir(<Clientes />, "Mercados Levante SA");
    expect(await within(ficha).findByText(/La cuenta que tenía elegida ya no está activa en Bancos/)).toBeInTheDocument();
    expect(valor(ficha, "Cuenta del cliente para cobrarle")).toBe("");
    cambiar(ficha, "Días hasta el vencimiento", "60");
    guardar(ficha);
    await waitFor(() => expect(putsDe("/clientes/c1/condiciones")).toHaveLength(1));
    expect(putsDe("/clientes/c1/condiciones")[0][1]).toMatchObject({ diasVencimiento: 60, cuentaBancariaSujetoId: null });
  });

  it("sin permiso para gestionar clientes ni ajustes de empresa se ve, pero no se toca", async () => {
    entrarCon(["cliente.leer"]);
    const ficha = await abrir(<Clientes />, "Mercados Levante SA");
    await waitFor(() => expect(valor(ficha, "Forma de cobro")).toBe("fp2"));
    expect(within(ficha).getByLabelText("Forma de cobro")).toBeDisabled();
    expect(within(ficha).getByLabelText("Día 1")).toBeDisabled();
    expect(within(ficha).getByLabelText("Banco propio")).toBeDisabled();
    expect(within(ficha).getByLabelText("Facturas")).toBeDisabled();
  });

  it("con permiso de clientes pero sin ajustes de empresa, las series no se pueden cambiar", async () => {
    entrarCon(["cliente.leer", "cliente.gestionar"]);
    const ficha = await abrir(<Clientes />, "Mercados Levante SA");
    await waitFor(() => expect(valor(ficha, "Facturas")).toBe("EXP"));
    expect(within(ficha).getByLabelText("Facturas")).toBeDisabled();
    expect(within(ficha).getByLabelText("Forma de cobro")).not.toBeDisabled();
  });
});

describe("Pestaña Empresa de la ficha de proveedor", () => {
  it("propone la cuenta de gasto del plan y la guarda con sus series de compra", async () => {
    const ficha = await abrir(<Proveedores />, "Envases del Turia SL");
    expect(within(ficha).getByText("Pago en Frutas del Sur SL")).toBeInTheDocument();
    expect(opciones(ficha, "Forma de pago")[0]).toBe("La de la ficha");
    expect(opciones(ficha, "Banco propio")[0]).toBe("El que se elija al pagar");
    expect(within(ficha).getByLabelText("Pedidos de compra")).toBeInTheDocument();
    expect(within(ficha).queryByLabelText("Facturas")).not.toBeInTheDocument();

    // La lista de cuentas de gasto: las del plan y las del PGC que aún no están (se dan de alta al contabilizar).
    await waitFor(() => expect(ficha.querySelectorAll("#pr_emp_gasto_lista option")).toHaveLength(4));
    cambiar(ficha, "Cuenta de gasto por defecto", "625");
    expect(within(ficha).getByText("Primas de seguros · se da de alta en el plan al contabilizar", { selector: "p" })).toBeInTheDocument();
    cambiar(ficha, "Cuenta de gasto por defecto", "62900077");
    expect(within(ficha).getByText("Subcuenta de 629 · Otros servicios: se da de alta al contabilizar", { selector: "p" })).toBeInTheDocument();
    cambiar(ficha, "Cuenta de gasto por defecto", "6290001");
    expect(within(ficha).getByText("Envases y embalajes", { selector: "p" })).toBeInTheDocument();
    cambiar(ficha, "Día 1", "15");
    cambiar(ficha, "Pedidos de compra", "PCX");
    guardar(ficha);

    await waitFor(() =>
      expect(putsDe("/proveedores/p1/condiciones")).toEqual([
        ["/proveedores/p1/condiciones", {
          formaPagoId: null, diasVencimiento: 0, diasPago: [15], cuentaBancariaSujetoId: null, cuentaBancariaEmpresaId: null, cuentaGasto: "6290001",
        }],
      ]),
    );
    await waitFor(() =>
      expect(post).toHaveBeenCalledWith("/series/asignaciones", { tipoDocumento: "PedidoCompra", ambito: "Proveedor", terceroId: "p1", prefijo: "PCX" }),
    );
  });

  it("rechaza una cuenta de gasto que no es de los grupos 6 o 2", async () => {
    const ficha = await abrir(<Proveedores />, "Envases del Turia SL");
    cambiar(ficha, "Cuenta de gasto por defecto", "4300001");
    guardar(ficha);
    expect(await within(ficha).findByText("La cuenta de gasto son de 3 a 12 dígitos de los grupos 6 (gastos) o 2 (inmovilizado).")).toBeInTheDocument();
    expect(put).not.toHaveBeenCalled();
  });

  it("sin contabilidad.leer no pide el plan de cuentas", async () => {
    entrarCon(["compra.leer", "gasto.gestionar"]);
    const ficha = await abrir(<Proveedores />, "Envases del Turia SL");
    expect(within(ficha).getByLabelText("Cuenta de gasto por defecto")).toBeInTheDocument();
    await waitFor(() => expect(get.mock.calls.some((c) => c[0] === "/proveedores/p1/condiciones")).toBe(true));
    expect(get.mock.calls.some((c) => c[0] === "/contabilidad/cuentas-gasto")).toBe(false);
  });
});

describe("Reglas del formulario de condiciones", () => {
  const base: FormCondiciones = {
    formaPagoId: "", diasVencimiento: "", dias: ["", "", ""], cuentaSujetoId: "", bancoPropioId: "", cuentaGasto: "", tarifaId: "", series: {},
  };

  it("revisa días hasta el vencimiento, días del mes y cuenta de gasto", () => {
    expect(revisarCondiciones(base, "cliente")).toBeNull();
    expect(revisarCondiciones({ ...base, diasVencimiento: "366" }, "cliente")).toBe("Los días hasta el vencimiento van de 0 a 365.");
    expect(revisarCondiciones({ ...base, diasVencimiento: "-1" }, "cliente")).toBe("Los días hasta el vencimiento van de 0 a 365.");
    expect(revisarCondiciones({ ...base, dias: ["0", "", ""] }, "proveedor")).toBe("El día de pago «0» no es un día del mes (1 a 31).");
    expect(revisarCondiciones({ ...base, dias: ["31", "1", ""] }, "cliente")).toBeNull();
    expect(revisarCondiciones({ ...base, cuentaGasto: "2130000" }, "proveedor")).toBeNull();
    expect(revisarCondiciones({ ...base, cuentaGasto: "62" }, "proveedor")).not.toBeNull();
    // En un cliente la cuenta de gasto no se usa: no se revisa ni se envía.
    expect(revisarCondiciones({ ...base, cuentaGasto: "430" }, "cliente")).toBeNull();
    expect(cuerpoCondiciones({ ...base, cuentaGasto: "6000000" }, "cliente", []).cuentaGasto).toBeNull();
  });

  it("solo envía la cuenta del tercero si sigue entre las suyas", () => {
    expect(cuerpoCondiciones({ ...base, cuentaSujetoId: "x" }, "cliente", ["y"]).cuentaBancariaSujetoId).toBeNull();
    expect(cuerpoCondiciones({ ...base, cuentaSujetoId: "y", dias: [" 5", "", "20"] }, "cliente", ["y"])).toEqual({
      formaPagoId: null, diasVencimiento: 0, diasPago: [5, 20], cuentaBancariaSujetoId: "y", cuentaBancariaEmpresaId: null, cuentaGasto: null, tarifaId: null,
    });
  });

  it("la tarifa de la empresa solo es de los clientes", () => {
    expect(cuerpoCondiciones({ ...base, tarifaId: "t1" }, "cliente", [])).toHaveProperty("tarifaId", "t1");
    expect(cuerpoCondiciones({ ...base, tarifaId: "t1" }, "proveedor", [])).not.toHaveProperty("tarifaId");
  });
});
