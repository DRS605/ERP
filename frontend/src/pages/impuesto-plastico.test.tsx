import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { apunteDeCuadre, ejerciciosHasta, libroImpreso, nombrePeriodo, periodosDe, regimenesDelApunte, type AsientoPlastico, type CuadrePlastico, type LiquidacionPlastico, type PeriodoPlastico } from "../lib/modelo592";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { faltan: [] as string[] } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.faltan.includes(p) } }));
vi.mock("../lib/hoy", async (original) => ({ ...(await original<typeof import("../lib/hoy")>()), hoyIso: () => "2027-01-12" }));

import { ProveedorToast } from "../lib/toast";
import { ImpuestoPlastico } from "./ImpuestoPlastico";

// A7f2: el modelo 592 de quien fabrica y de quien compra en la UE, y la devolución del A22.

const asiento = (a: Partial<AsientoPlastico>): AsientoPlastico => ({
  numero: 1, concepto: "Entrega", clave: "Envase", productoId: "tar", articulo: "Tarrina 500 ml", fecha: "2026-11-05", justificante: "FA2026/12", kg: 20, kgNoReciclado: 14, regimen: "Sujeto",
  tercero: "Bar Pepe", nif: "B12345674", deduce: false, motivo: null, origen: "Factura", documentoId: "f1", apunteId: null, ...a,
});
const cuadre = (c: Partial<CuadrePlastico>): CuadrePlastico => ({
  productoId: "tar", articulo: "Tarrina 500 ml", clave: "Envase", regimen: "Sujeto", inicial: 100, fabricado: 0, entregado: 20, bajas: 0, queda: 80, almacen: 78.5, diferencia: -1.5, diferenciaNoReciclado: -1.05, ...c,
});
const periodo = (p: Partial<PeriodoPlastico>): PeriodoPlastico => ({
  actividad: "Fabricante", ejercicio: 2026, periodo: "4T", mensual: false, desde: "2026-10-01", hasta: "2026-12-31", finPlazo: "2027-01-20", finDomiciliacion: "2027-01-15", finPlazoLibro: "2027-02-01",
  cip: "ES00046FP001A", casillas: { kg: 20, kgNoReciclado: 14, tipo: 0.45, cuota: 6.3, deduccion: 0, compensacion: 0, resultado: 6.3 }, destinos: ["Ingresar"], compensaciones: [], aFavor: 0,
  libro: [asiento({}), asiento({ numero: 2, concepto: "Baja", regimen: "PerdidoAntesDeEntregar", kg: 2, kgNoReciclado: 1.4, justificante: "Parte 4", tercero: null, nif: null, origen: "Apunte", documentoId: null, apunteId: "ap1" })],
  sinEfecto: [], cuadre: [cuadre({})], porRevisar: [], propuestas: [], avisos: [], presentada: null, cambios: null, impedimento: null,
  asiento: { lineas: [], impedimento: null, enFacturas: 6.3 }, ...p,
});
const presentada = (l: Partial<LiquidacionPlastico>): LiquidacionPlastico => ({
  id: "l1", actividad: "Fabricante", ejercicio: 2026, periodo: "3T", desde: "2026-07-01", hasta: "2026-09-30", cip: "ES00046FP001A", fecha: "2026-10-12", destino: "Ingresar", justificante: "592123", nrc: null, iban: null,
  estado: "Presentada", asientoNumero: 14, fechaPago: null, pagoNumero: null, aFavor: 0, caduca: null, compensaciones: [], kg: 50, kgNoReciclado: 40, tipo: 0.45, cuota: 18, deduccion: 0, compensacion: 0, resultado: 18, ...l,
});

let datos: PeriodoPlastico;
let lista: LiquidacionPlastico[];
function Donde() {
  const l = useLocation();
  return <span data-testid="ruta">{l.pathname + l.search}</span>;
}
const abrir = async (ruta = "/impuesto-plastico?actividad=Fabricante&ejercicio=2026&periodo=4T") => {
  render(<ProveedorToast><MemoryRouter initialEntries={[ruta]}><Donde /><Routes><Route path="/impuesto-plastico" element={<ImpuestoPlastico />} /></Routes></MemoryRouter></ProveedorToast>);
  await screen.findByRole("region", { name: "Declaración del periodo" });
};
const texto = (e: HTMLElement) => (e.textContent ?? "").replace(/\s/g, " ");
const pedidas = () => get.mock.calls.map((c) => c[0] as string).filter((r) => r.startsWith("/impuesto-plastico?"));
const region = (nombre: string) => screen.getByRole("region", { name: nombre });
const dialogo = () => screen.queryByRole("alertdialog") ?? screen.getByRole("dialog");
const poner = (etiqueta: string | RegExp, value: string) => fireEvent.change(within(dialogo()).getByLabelText(etiqueta), { target: { value } });

beforeEach(() => {
  vi.clearAllMocks();
  permisos.faltan = [];
  datos = periodo({});
  lista = [];
  get.mockImplementation((ruta: string) => Promise.resolve(
    ruta.startsWith("/impuesto-plastico?") ? datos
      : ruta.startsWith("/impuesto-plastico/presentadas") ? lista
        : ruta === "/impuesto-plastico/datos" ? { cipFabricante: "ES00046FP001A", cipAdquirente: null, mensual: false, contactoNombre: null, contactoTelefono: null, contactoEmail: null, oficinaFabricante: "Valencia" }
          : ruta === "/tesoreria/cuentas-bancarias/opciones" ? [{ id: "b1", alias: "Cuenta principal", iban: "ES9121000418450200051332", activa: true }]
            : ruta.startsWith("/productos/buscar") ? { elementos: [{ id: "bot", nombre: "Botella 1 l", referencia: "BOT-1", unidad: "ud", plastico: { clave: "Envase", kg: 0.05, kgReciclado: 0.02, regimen: "Sujeto", certificado: "UNE 15343", fabricado: true } }] }
              : []));
  post.mockResolvedValue({ asientoNumero: null });
  put.mockResolvedValue({});
  del.mockResolvedValue(undefined);
});

describe("utilidades", () => {
  it("los periodos son trimestres, o meses si la empresa declara cada mes", () => {
    expect(periodosDe(false).map((p) => p.valor)).toEqual(["1T", "2T", "3T", "4T"]);
    expect(periodosDe(true)).toHaveLength(12);
    expect([nombrePeriodo("2T", 2027), nombrePeriodo("2", 2027)]).toEqual(["2.º trimestre de 2027", "Febrero de 2027"]);
    expect(ejerciciosHasta(2026)).toEqual([2026, 2025, 2024, 2023]);
  });
  it("cada apunte admite solo las formas de tributar que le tocan", () => {
    expect(regimenesDelApunte("Baja", "Envase")).toEqual(["PerdidoAntesDeEntregar"]);
    expect(regimenesDelApunte("Entrega", "Envase")).toContain("EnviadoFuera");
    expect(regimenesDelApunte("Adquisicion", "Envase")).toContain("TraidoConSanitarios");
    expect(regimenesDelApunte("Devolucion", "Envase")).toEqual(["Sujeto"]);
  });
  it("la diferencia con el almacén se apunta como baja si falta y como fabricación si sobra, sin pasarse de fecha", () => {
    expect(apunteDeCuadre(cuadre({}), datos, "2027-01-12")).toMatchObject({ concepto: "Baja", kg: 1.5, kgNoReciclado: 1.05, fecha: "2026-12-31", regimen: "PerdidoAntesDeEntregar" });
    expect(apunteDeCuadre(cuadre({ diferencia: 3, diferenciaNoReciclado: 2.1 }), datos, "2026-11-02")).toMatchObject({ concepto: "Fabricacion", kg: 3, fecha: "2026-11-02", regimen: "Sujeto" });
  });
  it("el libro impreso lleva sus asientos numerados y el resultado", () => {
    const libro = libroImpreso(datos);
    expect(libro.titulo).toBe("Contabilidad de productos · 4.º trimestre de 2026");
    expect(libro.filas[0]).toEqual(["1", "05/11/2026", "Entrega", "Tarrina 500 ml", "FA2026/12", "20,000", "14,000", "Tributa", "Bar Pepe · B12345674"]);
    expect(libro.totales[3].replace(/\s/g, " ")).toBe("Resultado: 6,30 €");
    expect(new Set([libro.columnas.length, libro.totales.length, ...libro.filas.map((f) => f.length)]).size).toBe(1);
  });
});

describe("la declaración de un periodo", () => {
  it("se ve con sus casillas, sus plazos y su libro, y se cambia de declaración y de periodo", async () => {
    await abrir();
    const r = texto(region("Declaración del periodo"));
    expect(r).toContain("Modelo 592 · Fabricante · 4.º trimestre de 2026");
    expect(r).toContain("presentación hasta el 20/01/2027");
    expect(r).toContain("8Resultado6,30 €");
    expect(r).toContain("la presentación no genera asiento");
    expect(within(region("Contabilidad de productos")).getAllByRole("row")).toHaveLength(3);

    fireEvent.change(screen.getByLabelText("Periodo"), { target: { value: "2T" } });
    await waitFor(() => expect(pedidas().pop()).toBe("/impuesto-plastico?actividad=Fabricante&ejercicio=2026&periodo=2T"));
    fireEvent.click(screen.getByRole("button", { name: "Compras en la UE" }));
    await waitFor(() => expect(pedidas().pop()).toBe("/impuesto-plastico?actividad=Adquirente"));
    expect(screen.getByTestId("ruta").textContent).toBe("/impuesto-plastico?actividad=Adquirente");
  });

  it("mientras el periodo no acaba, dice por qué no se puede presentar", async () => {
    datos = periodo({ impedimento: "El periodo acaba el 31/12/2026: hasta entonces puede cambiar." });
    await abrir();
    expect(screen.getByText(/hasta entonces puede cambiar/)).toBeTruthy();
    expect((screen.getByRole("button", { name: "Registrar presentación" }) as HTMLButtonElement).disabled).toBe(true);
  });

  it("si faltan facturas por contabilizar, avisa y no propone el asiento", async () => {
    datos = periodo({ asiento: { impedimento: null, enFacturas: 0, lineas: [{ cuenta: "631", nombre: "Otros tributos", debe: 6.3, haber: 0, concepto: null }, { cuenta: "4755", nombre: "AEAT", debe: 0, haber: 6.3, concepto: null }] } });
    await abrir();
    expect(screen.getByRole("link", { name: "Comprobar facturas sin contabilizar" }).getAttribute("href")).toBe("/contabilidad");
    fireEvent.click(screen.getByRole("button", { name: "Registrar presentación" }));
    expect((within(dialogo()).getByLabelText("Contabilizarla") as HTMLInputElement).checked).toBe(false);
  });

  it("se registra con su justificante, su NRC y su asiento", async () => {
    datos = periodo({ actividad: "Adquirente", cuadre: [], asiento: { impedimento: null, enFacturas: null, lineas: [{ cuenta: "602", nombre: "Compras", debe: 6.3, haber: 0, concepto: null }, { cuenta: "4755", nombre: "AEAT", debe: 0, haber: 6.3, concepto: null }] } });
    post.mockResolvedValue({ asientoNumero: 27 });
    await abrir("/impuesto-plastico?actividad=Adquirente&ejercicio=2026&periodo=4T");
    fireEvent.click(screen.getByRole("button", { name: "Registrar presentación" }));
    expect(within(within(dialogo()).getByRole("table", { name: "Asiento" })).getAllByRole("row")).toHaveLength(3);
    poner("Número de justificante", " 5921 ");
    poner("NRC del pago", "NRC9");
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Registrar como presentada" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/impuesto-plastico/presentadas", {
      actividad: "Adquirente", ejercicio: 2026, periodo: "4T", fecha: "2027-01-12", destino: "Ingresar", justificante: "5921", nrc: "NRC9", iban: null, contabilizar: true, fechaAsiento: "2026-12-31",
    }));
    expect(await screen.findByText("Declaración registrada, con el asiento 27.")).toBeTruthy();
  });

  it("con saldo a favor se elige entre compensar y pedir la devolución, que lleva una cuenta", async () => {
    datos = periodo({ actividad: "Adquirente", cuadre: [], destinos: ["Compensar", "Devolver"], casillas: { ...datos.casillas, cuota: 0, deduccion: 6.3, resultado: -6.3 }, asiento: null });
    await abrir();
    fireEvent.click(screen.getByRole("button", { name: "Pedir la devolución" }));
    await waitFor(() => expect(pedidas().pop()).toContain("&destino=Devolver"));
    fireEvent.click(screen.getByRole("button", { name: "Registrar presentación" }));
    poner("IBAN para la devolución", "ES9121000418450200051332");
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Registrar como presentada" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/impuesto-plastico/presentadas", expect.objectContaining({ destino: "Devolver", iban: "ES9121000418450200051332", contabilizar: false })));
  });

  it("la ya presentada no se toca, y dice si algo ha cambiado después", async () => {
    datos = periodo({ presentada: presentada({ periodo: "4T", fecha: "2027-01-10" }), cambios: "Desde que se presentó ha cambiado: ahora daría 7,20 €." });
    await abrir();
    expect(screen.getByText("Presentada el 10/01/2027")).toBeTruthy();
    expect(screen.getByText(/ahora daría 7,20 €/)).toBeTruthy();
    for (const boton of ["Nuevo apunte", "Registrar presentación", "Corregir", "Quitar", "Registrar diferencia"]) expect(screen.queryByRole("button", { name: boton })).toBeNull();
  });
});

describe("lo que hay que mirar antes", () => {
  it("la diferencia con el almacén se apunta ya rellena", async () => {
    await abrir();
    fireEvent.click(screen.getByRole("button", { name: "Registrar diferencia" }));
    expect((within(dialogo()).getByLabelText(/Kilos de plástico/) as HTMLInputElement).value).toBe("1,5");
    expect(texto(dialogo())).toContain("Tarrina 500 mlCambiar");
    poner(/Justificante/, "Parte 9");
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Registrar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/impuesto-plastico/apuntes", expect.objectContaining({
      actividad: "Fabricante", concepto: "Baja", regimen: "PerdidoAntesDeEntregar", productoId: "tar", kg: 1.5, kgNoReciclado: 1.05, fecha: "2026-12-31", justificante: "Parte 9", tercero: null,
    })));
  });

  it("lo que quita una rectificativa se decide antes que la diferencia", async () => {
    datos = periodo({ porRevisar: [{ documentoId: "r1", documento: "R2026/1", fecha: "2026-12-02", corrige: "FA2026/12", productoId: "tar", articulo: "Tarrina 500 ml", clave: "Envase", kg: 3, kgNoReciclado: 2.1, tercero: "Bar Pepe", nif: "B12345674" }] });
    await abrir();
    expect(screen.queryByRole("button", { name: "Registrar diferencia" })).toBeNull();
    expect(screen.getByText("Avisos previos")).toBeTruthy();
    fireEvent.change(screen.getByLabelText("Resultado de R2026/1"), { target: { value: "VueltaAlAlmacen" } });
    expect(texto(dialogo())).toContain("Sin efecto en la cuota.");
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Registrar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/impuesto-plastico/apuntes", expect.objectContaining({ concepto: "VueltaAlAlmacen", documentoId: "r1", kg: 3, justificante: "R2026/1", tercero: "Bar Pepe" })));
  });

  it("un apunte nuevo calcula los kilos con la ficha del artículo; de lo reciclado, solo lo certificado", async () => {
    await abrir();
    fireEvent.click(screen.getByRole("button", { name: "Nuevo apunte" }));
    poner("Tipo", "Entrega");
    poner("Artículo", "bot");
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Botella 1 l/ }));
    poner("Cantidad (ud)", "200");
    expect((within(dialogo()).getByLabelText(/Kilos de plástico/) as HTMLInputElement).value).toBe("10");
    expect((within(dialogo()).getByLabelText(/no reciclados/) as HTMLInputElement).value).toBe("6");
    expect(texto(dialogo())).toContain("Suma 2,70 € de cuota.");
    poner("Tratamiento fiscal", "EnviadoFuera");
    expect(texto(dialogo())).toContain("Sin efecto en la cuota.");
  });

  it("un apunte se corrige y se quita", async () => {
    await abrir();
    fireEvent.click(screen.getByRole("button", { name: "Corregir" }));
    poner(/Kilos de plástico/, "2,5");
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/impuesto-plastico/apuntes/ap1", expect.objectContaining({ kg: 2.5, concepto: "Baja" })));
    fireEvent.click(await screen.findByRole("button", { name: "Quitar" }));
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Quitar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/impuesto-plastico/apuntes/ap1"));
  });

  it("la devolución propone las ventas fuera de España de lo comprado aquí", async () => {
    datos = periodo({
      actividad: "Devolucion", finDomiciliacion: null, finPlazoLibro: null, cuadre: [], libro: [], casillas: { ...datos.casillas, resultado: 0 },
      propuestas: [{ documentoId: "f9", documento: "FA2026/16", fecha: "2026-12-20", productoId: "ban", articulo: "Bandeja", clave: "Envase", kg: 36, kgNoReciclado: 36, tercero: "Embalagens Lda", nif: "PT501964843", origen: "Factura" }],
    });
    await abrir("/impuesto-plastico?actividad=Devolucion&ejercicio=2026&periodo=4T");
    expect(texto(region("Devolución que se puede solicitar"))).toContain("16,20 €");
    fireEvent.click(screen.getByRole("button", { name: "Pedir" }));
    poner(/Justificante/, "Factura 88 del proveedor");
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Registrar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/impuesto-plastico/apuntes", expect.objectContaining({ concepto: "Solicitud", motivo: "d", documentoId: "f9", kgNoReciclado: 36, nif: "PT501964843" })));
  });
});

describe("las presentadas", () => {
  it("se pagan, se completan y se anulan; las anuladas se ven aparte", async () => {
    lista = [presentada({ id: "l0", periodo: "2T", estado: "Anulada" }), presentada({})];
    await abrir();
    const t = await screen.findByRole("table", { name: "Declaraciones presentadas" });
    expect(within(t).getAllByRole("row")).toHaveLength(2);
    expect(within(t).getByText("Pendiente de pago")).toBeTruthy();
    fireEvent.click(screen.getByLabelText("Ver anuladas (1)"));
    expect(within(t).getAllByRole("row")).toHaveLength(3);

    fireEvent.click(within(t).getByRole("button", { name: "Justificante" }));
    fireEvent.click(within(dialogo()).getByRole("button", { name: /Cancelar/ }));
    fireEvent.click(within(t).getByRole("button", { name: "Anular" }));
    expect(texto(dialogo())).toContain("sus asientos se deshacen con otros contrarios");
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Anular" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/impuesto-plastico/presentadas/l1/anular", {}));
    fireEvent.click(within(t).getByRole("button", { name: "3.º trimestre de 2026" }));
    await waitFor(() => expect(pedidas().pop()).toContain("periodo=3T"));
  });

  it("la pagada se ve en verde", async () => {
    lista = [presentada({ fechaPago: "2026-10-19", pagoNumero: 15 })];
    await abrir();
    const pago = await screen.findByText("Pagada el 19/10/2026");
    expect(pago.className).toBe("pill ok");
    expect(screen.queryByRole("button", { name: "Pagar" })).toBeNull();
  });
});

it("los datos del impuesto se guardan, y al cambiar un CIP se quita su oficina", async () => {
  await abrir();
  fireEvent.click(screen.getByRole("button", { name: "Datos del impuesto" }));
  expect(await screen.findByText("Oficina de Valencia.")).toBeTruthy();
  poner("CIP como fabricante", "ES00028FP001A");
  expect(screen.queryByText("Oficina de Valencia.")).toBeNull();
  poner("Periodicidad de la declaración", "mes");
  fireEvent.click(within(dialogo()).getByRole("button", { name: "Guardar" }));
  await waitFor(() => expect(put).toHaveBeenCalledWith("/impuesto-plastico/datos", expect.objectContaining({ cipFabricante: "ES00028FP001A", mensual: true })));
});

it("quien solo consulta ve la declaración y no puede cambiar nada", async () => {
  permisos.faltan = ["contabilidad.gestionar", "datos.exportar"];
  lista = [presentada({})];
  await abrir();
  await screen.findByRole("table", { name: "Declaraciones presentadas" });
  for (const boton of ["Nuevo apunte", "Registrar presentación", "Corregir", "Registrar diferencia", "Pagar", "Anular", "Imprimir"]) expect(screen.queryByRole("button", { name: boton })).toBeNull();
  fireEvent.click(screen.getByRole("button", { name: "Datos del impuesto" }));
  expect(((await screen.findByLabelText("CIP como fabricante")) as HTMLInputElement).readOnly).toBe(true);
  expect(within(dialogo()).queryByRole("button", { name: "Guardar" })).toBeNull();
});
