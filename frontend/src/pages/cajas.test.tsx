// V4b2: las cajas del mostrador. Su ficha, abrirlas, contar al cerrarlas, el listado de cierres y vender o cobrar en ellas.
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: [] as string[] } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.sin.includes(p), token: "t", usuario: null, empresa: { id: "e1" } } }));

import { ApiError } from "../lib/api";
import { cajaDelPuesto, desgloseDe, leerCajaDelPuesto, sumaPiezas, textoDiferencia, type Caja, type ResumenTurno, type TurnoCaja } from "../lib/cajas";
import { eur } from "../lib/format";
import { ProveedorToast } from "../lib/toast";
import { Cajas } from "./Cajas";
import { CierresCaja } from "./CierresCaja";
import { Mostrador } from "./Mostrador";
import { cartera, lineaCartera, operacion } from "../lib/operaciones.fixture";
import { Pagos } from "./Pagos";

const liso = (t: string | null) => (t ?? "").replace(/\u00a0/g, " ");
const ABIERTA = { id: "t2", numero: 2, abiertoEn: "2026-12-24T08:00:00Z", abiertoPor: "Ana", fondo: 100, convieneRetirar: false };
const caja = (resto: Partial<Caja> = {}): Caja => ({
  id: "k1", codigo: "01", nombre: "Tienda", almacenId: "al1", almacen: "Tienda", centroCosteId: null, serieTickets: null, serieFacturas: null, fondoHabitual: 100, efectivoMaximo: 400, metodos: [], arqueoCiego: false, observaciones: null, activa: true,
  turno: ABIERTA, fondoPropuesto: 100, cierres: 1, ultimoCierre: "2026-12-23T19:00:00Z", ...resto,
});
const FERIA = caja({ id: "k2", codigo: "02", nombre: "Feria", almacenId: null, almacen: null, serieTickets: "TF", metodos: ["Efectivo", "Tarjeta"], turno: null, fondoPropuesto: 50, cierres: 0, ultimoCierre: null });
const turno = (resto: Partial<TurnoCaja> = {}): TurnoCaja => ({
  id: "t2", cajaId: "k1", caja: "Tienda", numero: 2, abiertoEn: "2026-12-24T08:00:00Z", abiertoPor: "Ana", fondo: 100, fondoAnterior: 100, diferenciaAlAbrir: 0, cerradoEn: null, cerradoPor: null,
  apuntes: [{ id: "a1", tipo: "Salida", motivo: "Compra", importe: 6.4, concepto: "Bolsas", quien: "Ana", en: "2026-12-24T09:00:00Z" }],
  formas: [{ metodo: "Efectivo", operaciones: 2, cobrado: 27, esperado: 120.6, contado: null, diferencia: null }, { metodo: "Tarjeta", operaciones: 1, cobrado: 30, esperado: 30, contado: null, diferencia: null }],
  desglose: [], cobrado: 57, diferencia: null, fondoFinal: 0, retirado: 0, nota: null, anotaciones: [], aCiegas: false, sePuedeReabrir: false,
  ventas: { tickets: { cuantas: 2, total: 45, primera: "T2026/000002", ultima: "T2026/000003" }, facturas: { cuantas: 1, total: 12, primera: "FA2026/000031", ultima: "FA2026/000031" }, anuladas: [], pendiente: 0, impuestos: [{ porcentajeIva: 21, porcentajeRecargo: 0, base: 47.11, cuotaIva: 9.89, cuotaRecargo: 0 }], personas: [] },
  cobros: [{ id: "m1", en: "2026-12-24T09:30:00Z", metodo: "Efectivo", importe: 27, documentoId: "f1", documento: "T2026/000002", tercero: null, esGasto: false }], metodos: [], fondoHabitual: 100, ...resto,
});
const CERRADO = turno({
  id: "t1", numero: 1, cerradoEn: "2026-12-23T19:00:00Z", cerradoPor: "Ana", diferencia: -2, fondoFinal: 100, retirado: 18.6, nota: "Un cambio mal dado", sePuedeReabrir: true,
  formas: [{ metodo: "Efectivo", operaciones: 2, cobrado: 27, esperado: 120.6, contado: 118.6, diferencia: -2 }], desglose: [{ valor: 50, cuantas: 2 }, { valor: 0.2, cuantas: 3 }],
});
const fila = (t: TurnoCaja): ResumenTurno => ({
  id: t.id, cajaId: t.cajaId, caja: t.caja, numero: t.numero, abiertoEn: t.abiertoEn, abiertoPor: t.abiertoPor, cerradoEn: t.cerradoEn, cerradoPor: t.cerradoPor, fondo: t.fondo, cobrado: t.cerradoEn ? t.cobrado : null, efectivo: null,
  retirado: t.cerradoEn ? t.retirado : null, fondoFinal: t.cerradoEn ? t.fondoFinal : null, diferencia: t.diferencia, diferenciaAlAbrir: 0, nota: t.nota,
});

let datos: Record<string, unknown>;
beforeEach(() => {
  localStorage.clear();
  permisos.sin = [];
  [get, post, put, del, archivo].forEach((f) => f.mockReset());
  datos = {
    "/cajas": [caja(), FERIA], "/cajas/k1": caja(), "/cajas/k1/turno": turno(), "/cajas/cierres": [fila(turno()), fila(CERRADO)], "/cajas/cierres/t1": CERRADO, "/cajas/cierres/t2": turno(),
    "/inventario/almacenes": [{ id: "al1", nombre: "Tienda" }, { id: "al2", nombre: "Central" }],
    "/series/activas": [{ tipoDocumento: "Ticket", prefijo: "T", nombre: "Tickets" }, { tipoDocumento: "Ticket", prefijo: "TT", nombre: "Terraza" }, { tipoDocumento: "Factura", prefijo: "FA", nombre: "Facturas" }],
    "/tickets/opciones": { metodos: ["Efectivo", "Tarjeta", "Bizum"], cobrosMaximos: 10, maximoTicket: 3000 }, "/tickets/articulos": [{ id: "p1", referencia: "A1", nombre: "Agua", unidad: "ud", precio: 2, hay: 20 }],
    "/tesoreria/operaciones/o1": operacion({ tipo: "Pago" }), "/tesoreria/cartera": cartera(lineaCartera({ tipo: "Gasto", documentoId: "g1", numero: "H-1", concepto: "Hielo", tercero: "Hielos SL", terceroId: null, pendiente: 80, importe: 80 })),
  };
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  post.mockImplementation(async (r: string, c: { lineas?: unknown[] } & Record<string, unknown>) => {
    if (r === "/tickets/prever") return { lineas: c.lineas!.map(() => ({ descripcion: "Agua", cantidad: 1, unidad: "ud", precio: 2, descuento: 0, importe: 2, codigoIva: "IVA21", porcentajeIva: 21, deDonde: null, precioFijo: false, hay: 20 })), base: 1.65, iva: 0.35, recargo: 0, total: 2, impuestos: [], serie: "T", necesitaFactura: null, avisos: [] };
    if (r === "/tickets") return { id: c.id, numeroCompleto: "T2026/000012", tipo: "Simplificada", total: 2 };
    if (r.endsWith("/abrir")) return caja({ id: r.split("/")[2], turno: ABIERTA });
    if (r.endsWith("/cerrar")) return CERRADO;
    if (r === "/tesoreria/operaciones") return operacion({ tipo: "Pago" });
    return turno();
  });
  put.mockImplementation(async () => turno());
  del.mockResolvedValue(turno({ apuntes: [] }));
});

function montar(ruta: string) {
  const router = createMemoryRouter([
    { path: "/cajas/:id?", element: <Cajas /> }, { path: "/cierres-caja/:id?", element: <CierresCaja /> }, { path: "/tpv", element: <Mostrador /> }, { path: "/pagos/:id?", element: <Pagos /> }, { path: "*", element: <p>otra pantalla</p> },
  ], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const pulsar = (name: string | RegExp, donde: Pick<typeof screen, "getByRole"> = screen) => fireEvent.click(donde.getByRole("button", { name }));
const escribir = (etiqueta: string | RegExp, value: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value } });
const ultimo = (f: typeof post, ruta: string) => f.mock.calls.filter((c) => c[0] === ruta).pop()?.[1] as Record<string, unknown>;

describe("Contar el dinero", () => {
  it("suma billetes y monedas sin perder céntimos y dice lo que falta o sobra", () => {
    expect(sumaPiezas({ 20: "3", 0.1: "3", 0.2: "1", 0.01: "2" })).toBe(60.52);
    expect(desgloseDe({ 20: "3", 5: "", 0.01: "2" })).toEqual([{ valor: 20, cuantas: 3 }, { valor: 0.01, cuantas: 2 }]);
    expect(liso(textoDiferencia(-2, eur))).toBe("Faltan 2,00 €");
    expect(liso(textoDiferencia(0.5, eur))).toBe("Sobran 0,50 €");
    expect(textoDiferencia(0, eur)).toBe("Cuadra");
  });

  it("si solo hay una caja, el puesto está en ella; si hay varias, en la que se eligió", () => {
    expect(cajaDelPuesto([caja()], null)?.id).toBe("k1");
    expect(cajaDelPuesto([caja(), FERIA], null)).toBeNull();
    expect(cajaDelPuesto([caja(), FERIA], "k2")?.id).toBe("k2");
    expect(cajaDelPuesto([caja({ activa: false }), FERIA], "k1")?.id).toBe("k2");
  });
});

describe("Cajas", () => {
  it("la lista dice cuál está abierta y por quién, y al dar de alta propone el código siguiente", async () => {
    montar("/cajas");
    expect((await screen.findByText("Tienda", { selector: "strong" })).closest("tr")).toHaveTextContent(/Abierta\s*Ana, 24\/12\/2026/);
    expect(screen.getByText("Feria").closest("tr")).toHaveTextContent(/Cerrada.*TF/);
    pulsar("+ Nueva caja");
    expect(await screen.findByLabelText(/^Código/)).toHaveValue("03");
    escribir(/^Nombre/, "Terraza");
    await screen.findByRole("option", { name: "Central" });
    escribir("Almacén de venta", "al2");
    fireEvent.click(screen.getByRole("tab", { name: "Cobros" }));
    fireEvent.click(await screen.findByLabelText("Bizum"));
    await screen.findByRole("option", { name: "TT · Terraza" });
    escribir("Serie de los tickets", "TT");
    escribir("Fondo habitual (€)", "75.5");
    pulsar(/^Guardar/);
    await waitFor(() => expect(post).toHaveBeenCalledWith("/cajas", expect.objectContaining({ codigo: "03", nombre: "Terraza", almacenId: "al2", serieTickets: "TT", fondoHabitual: 75.5, efectivoMaximo: null, metodos: ["Efectivo", "Tarjeta"], arqueoCiego: false })));
  });

  it("abierta no se puede dar de baja; cerrada se abre desde su ficha", async () => {
    montar("/cajas/k1");
    expect(await screen.findByRole("button", { name: "Ver progreso" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Dar de baja" })).toBeNull();
    cleanup();
    datos["/cajas/k2"] = FERIA;
    montar("/cajas/k2");
    pulsar("Abrir la caja", await screen.findByRole("button", { name: "Dar de baja" }).then(() => screen));
    const dialogo = await screen.findByRole("dialog", { name: "Abrir la caja «Feria»" });
    expect(screen.getByLabelText("Efectivo contado (€)")).toHaveValue(50);
    pulsar("Desglose de billetes y monedas", within(dialogo));
    escribir("Cantidad de 20 €", "2");
    escribir("Cantidad de 50 cts", "3");
    expect(screen.getByLabelText("Efectivo contado (€)")).toHaveValue(41.5);
    pulsar("Abrir la caja", within(dialogo));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/cajas/k2/abrir", { fondo: 41.5, nota: null }));
  });
});

describe("Cierres de caja", () => {
  it("los pide filtrados y dice lo que faltó", async () => {
    montar("/cierres-caja");
    expect(liso((await screen.findByText("Cierre 1")).closest("tr")!.textContent)).toContain("−2,00 €");
    expect(screen.getByText("Cierre 2").closest("tr")).toHaveTextContent("Abierta");
    fireEvent.click(screen.getByLabelText("Solo con diferencias"));
    escribir("Caja", "k1");
    await waitFor(() => expect(get.mock.calls[get.mock.calls.length - 1][0]).toMatch(/^\/cajas\/cierres\?(?=.*cajaId=k1)(?=.*conDiferencia=true)/));
  });

  it("el cierre enseña lo contado, los billetes, lo vendido y cada cobro, y se puede volver a abrir diciendo por qué", async () => {
    const router = montar("/cierres-caja/t1");
    const arqueo = await screen.findByRole("table", { name: "Arqueo" });
    expect(liso(arqueo.textContent)).toContain("120,60 €118,60 €−2,00 €");
    expect(liso(screen.getByRole("table", { name: "Efectivo de caja" }).textContent)).toMatch(/Compra: Bolsas.*−6,40 €.*Efectivo en caja100,00 €/);
    expect(screen.getByText("50 €", { exact: false, selector: "li" })).toHaveTextContent("2 de 50 €");
    expect(screen.queryByRole("button", { name: /^Quitar/ })).toBeNull();
    fireEvent.click(screen.getByRole("tab", { name: "Ventas" }));
    expect(screen.getByText("T2026/000002 a T2026/000003")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("tab", { name: /^Cobros/ }));
    pulsar("Volver a abrir");
    const dialogo = await screen.findByRole("alertdialog").catch(() => screen.getByRole("dialog"));
    fireEvent.change(within(dialogo).getByRole("textbox"), { target: { value: "Se contó mal" } });
    pulsar("Volver a abrir", within(dialogo));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/cajas/cierres/t1/reabrir", { motivo: "Se contó mal" }));
    fireEvent.click(screen.getByRole("tab", { name: /^Cobros/ }));
    pulsar("T2026/000002");
    expect(await screen.findByText("otra pantalla")).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/facturas/f1");
  });

  it("la que sigue abierta se cierra contando: no se cierra sin contar ni dejando más de lo que hay", async () => {
    montar("/cierres-caja/t2");
    fireEvent.click(await screen.findByRole("button", { name: /^Quitar Compra/ }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/cajas/k1/turno/apuntes/a1"));
    pulsar("Cerrar la caja");
    const dialogo = await screen.findByRole("dialog", { name: "Cerrar la caja «Tienda»" });
    await within(dialogo).findByLabelText("Cantidad de 50 €");
    pulsar("Cerrar la caja", within(dialogo));
    expect(await within(dialogo).findByRole("alert")).toHaveTextContent("Indica el efectivo contado. Si no hay, 0.");
    escribir("Cantidad de 50 €", "2");
    escribir("Cantidad de 20 €", "1");
    expect(liso(dialogo.textContent)).toContain("Efectivo teórico 120,60 € Faltan 0,60 €");
    pulsar("Cerrar la caja", within(dialogo));
    expect(await within(dialogo).findByText("Indica el importe de tarjeta.")).toBeInTheDocument();
    pulsar(/^Coincide con/, within(dialogo));
    escribir("Efectivo que queda en caja (€)", "150");
    pulsar("Cerrar la caja", within(dialogo));
    expect(await within(dialogo).findByText("El importe supera el efectivo en caja.")).toBeInTheDocument();
    escribir("Efectivo que queda en caja (€)", "100");
    expect(liso(dialogo.textContent)).toContain("Retirada 20,00 €");
    pulsar("Cerrar la caja", within(dialogo));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/cajas/k1/cerrar", {
      contado: [{ metodo: "Efectivo", importe: 120 }, { metodo: "Tarjeta", importe: 30 }], fondoFinal: 100, desglose: [{ valor: 50, cuantas: 2 }, { valor: 20, cuantas: 1 }], nota: null,
    }));
    expect(liso((await screen.findByRole("dialog", { name: "Caja «Tienda» cerrada" })).textContent)).toContain("Faltan 2,00 €");
  });

  it("a ciegas no dice lo que tendría que haber hasta que se cierra", async () => {
    datos["/cajas/k1/turno"] = turno({ aCiegas: true, ventas: null, cobros: [], cobrado: null, formas: [{ metodo: "Efectivo", operaciones: 2, cobrado: null, esperado: null, contado: null, diferencia: null }, { metodo: "Tarjeta", operaciones: 1, cobrado: null, esperado: null, contado: null, diferencia: null }] });
    datos["/cajas/cierres/t2"] = datos["/cajas/k1/turno"];
    montar("/cierres-caja/t2");
    pulsar("Cerrar la caja", await screen.findByText("Arqueo a ciegas: el importe teórico se muestra al cerrar.").then(() => screen));
    const dialogo = await screen.findByRole("dialog", { name: "Cerrar la caja «Tienda»" });
    await within(dialogo).findByLabelText("Tarjeta (€)");
    escribir("Cantidad de 50 €", "2");
    expect(dialogo).not.toHaveTextContent(/Efectivo teórico|Faltan|Coincide/);
    expect(dialogo).toHaveTextContent("1 cobro");
  });
});

describe("Vender en una caja", () => {
  it("pregunta en cuál se cobra, la abre, vende de su almacén y lo cobrado va a ella", async () => {
    datos["/cajas"] = [caja({ turno: null }), FERIA];
    montar("/tpv");
    pulsar(/^Tienda/, await screen.findByRole("heading", { name: "Caja de este puesto" }).then(() => screen));
    expect(leerCajaDelPuesto("e1")).toBe("k1");
    expect(liso((await screen.findByRole("region", { name: "Caja" })).textContent)).toMatch(/está cerrada.*con 100,00 € en caja/);
    expect(get.mock.calls.some((c) => String(c[0]).startsWith("/tickets/articulos"))).toBe(false);
    pulsar("Abrir la caja");
    datos["/cajas"] = [caja(), FERIA];
    pulsar("Abrir la caja", within(await screen.findByRole("dialog")));
    pulsar(/Agua/, await screen.findByRole("button", { name: "Caja Tienda" }).then(async () => { await screen.findByRole("button", { name: /Agua/ }); return screen; }));
    expect(get.mock.calls.find((c) => String(c[0]).startsWith("/tickets/articulos"))?.[0]).toContain("almacenId=al1");
    await waitFor(() => expect(ultimo(post, "/tickets/prever")).toMatchObject({ cajaId: "k1" }));
    await waitFor(() => expect(screen.getByRole("button", { name: /^Cobrar/ })).toBeEnabled());
    pulsar(/^Cobrar/);
    const cobrar = await screen.findByRole("dialog", { name: "Cobrar" });
    pulsar(/^Cobrar\s2,00/, within(cobrar));
    await waitFor(() => expect(ultimo(post, "/tickets")).toMatchObject({ cajaId: "k1", cobros: [{ metodo: "Efectivo", importe: 2, entregado: null }] }));
  });

  it("solo deja cobrar como se cobra en esa caja, y desde mil euros no ofrece el efectivo", async () => {
    datos["/cajas"] = [{ ...FERIA, turno: ABIERTA }];
    const antes = post.getMockImplementation()!;
    post.mockImplementation(async (r: string, c: never) => (r === "/tickets/prever" ? { ...(await antes(r, c)), sinEfectivo: "Una operación de 1.000,00 € o más no se puede pagar en efectivo" } : antes(r, c)));
    montar("/tpv");
    fireEvent.click(await screen.findByRole("button", { name: /Agua/ }));
    await waitFor(() => expect(screen.getByRole("button", { name: /^Cobrar/ })).toBeEnabled());
    pulsar(/^Cobrar/);
    const cobrar = await screen.findByRole("dialog", { name: "Cobrar" });
    expect(within(cobrar).getByRole("button", { name: "Tarjeta" })).toBeInTheDocument();
    expect(within(cobrar).queryByRole("button", { name: "Bizum" })).toBeNull();
    expect(within(cobrar).queryByRole("button", { name: "Efectivo" })).toBeNull();
    expect(cobrar).toHaveTextContent("no se puede pagar en efectivo");
  });

  it("si alguien la cierra mientras se cobra, lo dice y pide abrirla sin perder el ticket", async () => {
    datos["/cajas"] = [caja()];
    const antes = post.getMockImplementation()!;
    post.mockImplementation(async (r: string, c: never) => {
      if (r === "/tickets") { datos["/cajas"] = [caja({ turno: null })]; throw new ApiError("La caja «Tienda» está cerrada.", 409, "caja.cerrada"); }
      return antes(r, c);
    });
    montar("/tpv");
    fireEvent.click(await screen.findByRole("button", { name: /Agua/ }));
    await waitFor(() => expect(screen.getByRole("button", { name: /^Cobrar/ })).toBeEnabled());
    pulsar(/^Cobrar/);
    pulsar(/^Cobrar\s2,00/, within(await screen.findByRole("dialog", { name: "Cobrar" })));
    expect(await screen.findByRole("heading", { name: "La caja «Tienda» está cerrada" })).toBeInTheDocument();
    expect(localStorage.getItem("coreevo.mostrador.e1")).toContain("p1");
  });

  it("avisa de que hay mucho dinero y deja sacarlo; quien no cobra vende sin caja", async () => {
    datos["/cajas"] = [caja({ turno: { ...ABIERTA, convieneRetirar: true } })];
    montar("/tpv");
    expect(liso((await screen.findByText(/^Más de/)).textContent)).toContain("Más de 400,00 € en caja.");
    pulsar("Retirar efectivo");
    escribir("Importe (€)", "300");
    pulsar("Registrar salida");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/cajas/k1/turno/apuntes", { tipo: "Salida", motivo: "Banco", importe: 300, concepto: null }));
    cleanup();
    permisos.sin = ["cobro.registrar"];
    datos["/cajas"] = [caja({ turno: null })];
    montar("/tpv");
    fireEvent.click(await screen.findByRole("button", { name: /Agua/ }));
    await waitFor(() => expect(ultimo(post, "/tickets/prever")).toBeDefined());
    expect(ultimo(post, "/tickets/prever")).not.toHaveProperty("cajaId");
  });
});

describe("Pagar un gasto desde la caja", () => {
  it("en efectivo propone la que está abierta y por transferencia ninguna", async () => {
    montar("/pagos");
    fireEvent.click((await screen.findByText("Hielo")).closest("tr")!);
    expect(await screen.findByLabelText("Caja")).toHaveValue("");
    escribir("Medio de pago", "Efectivo");
    expect(screen.getByLabelText("Caja")).toHaveValue("caja:k1");
    expect(within(screen.getByLabelText("Caja")).queryByRole("option", { name: "Feria" })).toBeNull();
    pulsar("Registrar pago");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/operaciones", expect.objectContaining({ tipo: "Pago", medio: "Efectivo", cajaId: "k1", partidas: [{ tipo: "Gasto", documentoId: "g1", vencimiento: 1, importe: 80 }] })));
  });

  it("lo que se lleva al banco dice a qué cuenta", async () => {
    datos["/cajas"] = [caja({ turno: { ...ABIERTA, convieneRetirar: true } })];
    datos["/tesoreria/cuentas-bancarias/opciones"] = [{ id: "b1", alias: "Principal", iban: "ES21", activa: true, predeterminada: true }, { id: "b2", alias: "Ahorro", iban: "ES22", activa: true }];
    montar("/tpv");
    await screen.findByText(/^Más de/);
    pulsar("Retirar efectivo");
    escribir("Importe (€)", "300");
    await waitFor(() => expect(screen.getByLabelText("Cuenta bancaria")).toHaveValue("b1"));
    escribir("Cuenta bancaria", "b2");
    pulsar("Registrar salida");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/cajas/k1/turno/apuntes", { tipo: "Salida", motivo: "Banco", importe: 300, concepto: null, cuentaBancariaId: "b2" }));
  });
});
