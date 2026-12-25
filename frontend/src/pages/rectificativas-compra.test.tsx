// C5a en React: las facturas rectificativas del proveedor. Se registran desde la factura que corrigen o sueltas, se ven en las dos fichas, y lo que queda a favor de la empresa se descuenta o se reembolsa.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo: vi.fn() } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { facturaCompra, facturaCompraAbierta, facturaCompraEnLista, lineaFacturaCompra, pagosDeFacturaCompra, paraFacturaCompra, rectificacionDeCompra, rutasDeFacturasCompra } from "../lib/facturasCompra.fixture";
import { totalEscrito, facturaCompraVacia, lineaDeFactura, type FacturaCompra } from "../lib/facturasCompra";
import { causaDeCompra, conCausa, faltaEnRectificacion, rectificacionVacia, rectificadaSinRegistrar } from "../lib/rectificativasCompra";
import { Conciliacion } from "./Conciliacion";
import { FacturasCompra } from "./FacturasCompra";
import { Pagos } from "./Pagos";

const NORTE = { id: "pr4", sujetoId: "s4", codigo: "4", nombre: "Cartonajes Norte SL", regimenIva: "General", codigoIvaDefecto: null, divisa: null, porcentajeIrpfDefecto: 0 };
/** Diez cajas a 12,10 € y cien metros de film a 0,50 € con un 10 % de descuento. */
const ORIGINAL = facturaCompra({ lineas: [lineaFacturaCompra("lf1", "Cajas"), lineaFacturaCompra("lf2", "Film", { cantidad: 100, precioUnitario: 0.5, descuento: 10, importe: 45, base: 45, codigoIva: "IVA10", porcentajeIva: 10, cuenta: "602" })], total: 195.91 });
const ABONO = facturaCompra({
  id: "r1", numeroCompleto: "FC2026/00002", numeroFacturaProveedor: "R-1", lineas: [lineaFacturaCompra("lr1", "Cajas", { cantidad: -2, importe: -24.2, base: -24.2, rectifica: { facturaId: "f1", lineaId: "lf1" } })], baseImponible: -24.2, cuotaIva: -5.08, total: -29.28,
  desglose: [{ codigoIva: "IVA21", porcentajeIva: 21, porcentajeRecargo: 0, operacion: "Interior", porcentajeDeducible: 100, base: -24.2, cuota: -5.08, recargo: 0, cuotaDeducible: -5.08 }],
  vencimientos: [{ numero: 1, fecha: "2026-12-20", importe: -29.28 }], rectificacion: rectificacionDeCompra(),
});
let datos: Record<string, unknown>;
const BASE = (): Record<string, unknown> => ({
  ...rutasDeFacturasCompra(ORIGINAL, ABONO), "/compras/facturas/nueva": paraFacturaCompra(), "/proveedores/pr4": NORTE, "/proveedores/buscar": { elementos: [NORTE] },
  "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2 }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, recargoEquivalencia: 1.4 }],
  "/divisas": [{ codigo: "EUR", nombre: "Euro", simbolo: "€", ultimo: null }], "/empresas/actual": { regimenIva: "General" },
});
type Linea = { descripcion: string; cantidad: number; precioUnitario: number; codigoIva: string | null; rectificaLineaId: string | null };
type Mandado = Record<string, unknown> & { lineas: Linea[]; rectifica: Record<string, unknown> | null };
/** Lo que calcula el servidor: la base y el 21 % de lo que se le manda. */
let prevista: Partial<FacturaCompra>;
const calcular = ({ factura }: { factura: Mandado }) => {
  const lineas = factura.lineas.map((l, i) => lineaFacturaCompra(`c${i}`, l.descripcion, { cantidad: l.cantidad, precioUnitario: l.precioUnitario, importe: l.cantidad * l.precioUnitario, base: l.cantidad * l.precioUnitario, codigoIva: l.codigoIva ?? "IVA21" }));
  const base = Math.round(lineas.reduce((t, l) => t + l.base, 0) * 100) / 100, cuota = Math.round(base * 21) / 100, total = Math.round((base + cuota) * 100) / 100;
  return {
    avisos: [], factura: facturaCompra({
      lineas, baseImponible: base, cuotaIva: cuota, total, vencimientos: [{ numero: 1, fecha: "2026-12-20", importe: total }],
      desglose: [{ codigoIva: "IVA21", porcentajeIva: 21, porcentajeRecargo: 0, operacion: "Interior", porcentajeDeducible: 100, base, cuota, recargo: 0, cuotaDeducible: cuota }], ...prevista,
    }),
  };
};

function montar(ruta: string, mas: Record<string, unknown> = {}) {
  datos = { ...BASE(), ...mas };
  const router = createMemoryRouter([{ path: "/facturas-compra/:id?", element: <FacturasCompra /> }, { path: "/pagos", element: <Pagos /> }, { path: "/conciliacion", element: <Conciliacion /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
beforeEach(() => {
  [get, post, put, del].forEach((f) => f.mockReset());
  prevista = {};
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  post.mockImplementation((r: string, cuerpo: never) => Promise.resolve(r === "/compras/facturas/calcular" ? calcular(cuerpo) : r === "/tesoreria/conciliacion" ? datos[r] : r === "/compras/facturas" ? ABONO : undefined));
  put.mockResolvedValue(ABONO);
  del.mockResolvedValue(undefined);
});
const pulsar = (nombre: string | RegExp) => fireEvent.click(screen.getByRole("button", { name: nombre }));
const poner = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const mandado = (ruta: string) => post.mock.calls.filter(([r]) => r === ruta).slice(-1)[0]?.[1] as Mandado;
const pestana = (nombre: string) => fireEvent.click(screen.getByRole("tab", { name: nombre }));
const dialogo = () => screen.getByRole("dialog");

describe("Registrar una rectificativa del proveedor", () => {
  it("desde la factura que corrige: trae su proveedor, sus líneas y manda en negativo lo que se abona", async () => {
    const router = montar("/facturas-compra/f1");
    fireEvent.click(await screen.findByRole("button", { name: "Registrar rectificativa" }));
    expect(router.state.location.search).toBe("?rectifica=f1");
    expect(await screen.findByRole("heading", { name: "Nueva factura rectificativa de compra" })).toBeInTheDocument();
    const rectificadas = await screen.findByRole("table", { name: "Facturas rectificadas" });
    for (const x of ["F-900", "10/12/2026", "FC2026/00001", "195,91"]) expect(rectificadas).toHaveTextContent(x);
    expect(screen.getByLabelText("Tipo de documento")).toHaveValue("Rectificativa");
    expect(screen.queryByRole("tab", { name: "Vencimientos" })).toBeNull();

    // Sin la causa no se puede registrar.
    poner("Nº de factura del proveedor", "R-1");
    pulsar("Líneas de la factura rectificada");
    await within(dialogo()).findByText("Cajas");
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Cancelar" }));
    pulsar(/Registrar factura/);
    expect(await screen.findByText("Indica la causa de la rectificación.")).toBeInTheDocument();

    poner("Causa", "DevolucionMercancia");
    expect(screen.getByLabelText("Clave de declaración")).toHaveTextContent("Según causa · R1");
    pulsar("Líneas de la factura rectificada");
    fireEvent.change(await within(dialogo()).findByLabelText("Cantidad abonada de Cajas"), { target: { value: "2" } });
    expect(within(dialogo()).getByText("Cajas").closest("tr")).toHaveTextContent("−24,20");
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Añadir a la rectificativa" }));
    expect(screen.queryByRole("dialog")).toBeNull();
    await waitFor(() => expect(mandado("/compras/facturas/calcular")).toBeTruthy());
    pulsar(/Registrar factura/);
    await waitFor(() => expect(mandado("/compras/facturas")).toBeTruthy());
    const f = mandado("/compras/facturas");
    expect(f.lineas).toEqual([expect.objectContaining({ descripcion: "Cajas", cantidad: -2, precioUnitario: 12.1, codigoIva: "IVA21", rectificaLineaId: "lf1" })]);
    expect(f.rectifica).toEqual({ metodo: "Diferencias", causa: "DevolucionMercancia", clave: null, explicacion: null, desde: null, hasta: null, facturas: [{ facturaId: "f1" }] });
  });

  it("de una diferencia de precio manda lo que baja cada unidad, con el descuento que se indique", async () => {
    montar("/facturas-compra/nuevo?rectifica=f1");
    await screen.findByRole("table", { name: "Facturas rectificadas" });
    poner("Causa", "DescuentoPosterior");
    expect(screen.getByLabelText("Periodo del descuento, desde")).toBeInTheDocument();
    pulsar("Líneas de la factura rectificada");
    fireEvent.change(await within(dialogo()).findByLabelText("Descuento, %"), { target: { value: "5" } });
    // El film se facturó a 0,45 € ya con su descuento.
    expect(within(dialogo()).getByLabelText("Precio correcto de Film")).toHaveValue(0.4275);
    fireEvent.change(within(dialogo()).getByLabelText("Precio correcto de Cajas"), { target: { value: "11" } });
    fireEvent.click(within(dialogo()).getByLabelText("Seleccionar Film"));
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Añadir a la rectificativa" }));
    await waitFor(() => expect(mandado("/compras/facturas/calcular")).toBeTruthy());
    expect((mandado("/compras/facturas/calcular") as unknown as { factura: Mandado }).factura.lineas).toEqual([
      expect.objectContaining({ cantidad: 10, precioUnitario: -1.1, rectificaLineaId: "lf1" }), expect.objectContaining({ cantidad: 100, precioUnitario: -0.0225, descuento: 0, cuenta: "602", rectificaLineaId: "lf2" }),
    ]);
  });

  it("descuenta de lo que se puede abonar lo que ya abonó otra rectificativa", async () => {
    montar("/facturas-compra/nuevo?rectifica=f1", {
      "/compras/facturas/f1": facturaCompraAbierta(ORIGINAL, { rectificativas: [{ id: "r1", numero: "FC2026/00002", numeroProveedor: "R-1", fecha: "2026-12-20", metodo: "Diferencias", causa: "DevolucionMercancia", clave: "R1", estado: "Registrado", rectificadaId: "f1", total: -29.28 }] }),
    });
    await screen.findByRole("table", { name: "Facturas rectificadas" });
    poner("Causa", "DiferenciaCantidad");
    pulsar("Líneas de la factura rectificada");
    expect(await within(dialogo()).findByLabelText("Cantidad abonada de Cajas")).toHaveValue(8);
    expect(within(dialogo()).getByText("Cajas").closest("tr")).toHaveTextContent("Pendiente de abonar 8");
    fireEvent.change(within(dialogo()).getByLabelText("Cantidad abonada de Cajas"), { target: { value: "9" } });
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Añadir a la rectificativa" }));
    expect(await within(dialogo()).findByText("De «Cajas» quedan 8 por abonar.")).toBeInTheDocument();
  });

  it("por sustitución copia las líneas enteras y enseña la diferencia con la que sustituye", async () => {
    montar("/facturas-compra/nuevo?rectifica=f1");
    await screen.findByRole("table", { name: "Facturas rectificadas" });
    poner("Causa", "ErrorDatos");
    expect(screen.getByLabelText("Método")).toHaveValue("Sustitucion");
    expect(screen.getByLabelText("Clave de declaración")).toHaveTextContent("Según causa · R4");
    prevista = {
      total: -5, baseImponible: 0, rectificacion: rectificacionDeCompra({ metodo: "Sustitucion", causa: "ErrorDatos", sustituido: { total: 195.91, totalDivisa: 195.91, retencion: 0 } }),
      desglose: [{ codigoIva: "IVA21", porcentajeIva: 21, porcentajeRecargo: 0, operacion: "Interior", porcentajeDeducible: 100, base: 157.78, cuota: 33.13, recargo: 0, cuotaDeducible: 33.13 },
        { codigoIva: "IVA21", porcentajeIva: 21, porcentajeRecargo: 0, operacion: "Interior", porcentajeDeducible: 100, base: -166, cuota: -29.91, recargo: 0, cuotaDeducible: -29.91, deRectificada: true }],
    };
    pulsar("Líneas de la factura rectificada");
    await within(dialogo()).findByText("Film");
    expect(within(dialogo()).queryByLabelText(/Cantidad abonada/)).toBeNull();
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Añadir a la rectificativa" }));
    const totales = await waitFor(() => { const t = document.querySelector(".totales-documento:not(.calculando)")!; expect(t).toHaveTextContent("Diferencia"); return t; });
    for (const x of ["Base imponible157,78", "Total190,91", "Factura sustituida−195,91", "Diferencia−5,00"]) expect(totales.textContent!.replace(/\s/g, "")).toContain(x.replace(/\s/g, ""));
    expect((mandado("/compras/facturas/calcular") as unknown as { factura: Mandado }).factura.lineas).toEqual([
      expect.objectContaining({ cantidad: 10, precioUnitario: 12.1, rectificaLineaId: "lf1" }), expect.objectContaining({ cantidad: 100, precioUnitario: 0.5, descuento: 10, rectificaLineaId: "lf2" }),
    ]);
  });

  it("suelta: se eligen las facturas del proveedor o se escriben las que no están registradas, y las líneas nuevas restan", async () => {
    montar("/facturas-compra/nuevo?proveedor=pr4", { "/compras/facturas": { hayMas: false, facturas: [facturaCompraEnLista(ORIGINAL), facturaCompraEnLista(facturaCompra({ id: "f9", numeroFacturaProveedor: "F-9", estado: "Anulado" }))] } });
    fireEvent.change(await screen.findByLabelText("Tipo de documento"), { target: { value: "Rectificativa" } });
    expect(screen.getByText("Sin líneas.")).toBeInTheDocument();
    pulsar("Seleccionar facturas");
    fireEvent.click(await within(dialogo()).findByLabelText("Seleccionar F-900"));
    expect(within(dialogo()).queryByText("F-9")).toBeNull();
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Añadir" }));
    expect(await screen.findByRole("table", { name: "Facturas rectificadas" })).toHaveTextContent("F-900");
    pulsar("Factura sin registrar");
    poner("Número de la factura rectificada 2", "F-12");
    poner("Fecha de la factura rectificada 2", "2025-11-03");
    poner("Causa", "Otra");
    poner("Motivo", "Bonificación pactada");
    pulsar("Línea sin artículo");
    expect(screen.getByLabelText("Cantidad de la línea 1")).toHaveValue(-1);
    poner("Descripción de la línea 1", "Bonificación");
    poner("Precio de Bonificación", "50");
    await waitFor(() => expect(document.querySelector(".totales-documento")).toHaveTextContent("−60,50"));
    // El total del documento se puede escribir sin signo.
    poner("Total de la factura", "60.5");
    expect(document.querySelector(".totales-documento")!.parentElement).not.toHaveTextContent("con el total calculado");
    poner("Nº de factura del proveedor", "AB-3");
    pulsar(/Registrar factura/);
    await waitFor(() => expect(mandado("/compras/facturas")).toBeTruthy());
    const f = mandado("/compras/facturas");
    expect(f.rectifica).toMatchObject({ causa: "Otra", explicacion: "Bonificación pactada", facturas: [{ facturaId: "f1" }, { numero: "F-12", fecha: "2025-11-03" }] });
    expect(f.totalFactura).toBe(-60.5);
    expect(f.lineas[0]).toMatchObject({ cantidad: -1, precioUnitario: 50, rectificaLineaId: null });
  });
});

describe("La ficha", () => {
  it("de la rectificativa enseña por qué y qué factura corrige; la de la factura, que está rectificada y no cambia sus importes", async () => {
    const rectificativa = { id: "r1", numero: "FC2026/00002", numeroProveedor: "R-1", fecha: "2026-12-20", metodo: "Diferencias", causa: "DevolucionMercancia", clave: "R1", estado: "Registrado", rectificadaId: "f1", total: -29.28 };
    montar("/facturas-compra/f1", { "/compras/facturas/f1": facturaCompraAbierta(ORIGINAL, { rectificativas: [rectificativa as never] }) });
    expect((await screen.findByText("Rectificada por")).closest("div")).toHaveTextContent("R-1");
    expect(screen.queryByLabelText("Cantidad de Cajas")).toBeNull();
    expect(screen.getByLabelText("Nº de factura del proveedor")).toBeDisabled();
    expect(screen.queryByRole("button", { name: "Anular" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Imprimir" })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "R-1" }));
    expect(await screen.findByRole("heading", { name: /Factura rectificativa de compra FC2026\/00002/ })).toBeInTheDocument();
    expect(await screen.findByLabelText("Causa")).toHaveValue("DevolucionMercancia");
    expect(screen.getByRole("table", { name: "Facturas rectificadas" })).toHaveTextContent("F-900");
    expect(screen.getByLabelText("Cantidad de Cajas")).toHaveValue(-2);
    poner("Motivo", "Cajas rotas");
    pulsar("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalled());
    expect(put.mock.calls[0][1]).toMatchObject({ rectifica: { causa: "DevolucionMercancia", explicacion: "Cajas rotas", facturas: [{ facturaId: "f1" }] }, lineas: [{ id: "lr1", cantidad: -2, rectificaLineaId: "lf1" }] });
  });

  it("descuenta lo que queda a favor de otra factura, registra el reembolso y deshace los dos", async () => {
    montar("/facturas-compra/r1", {
      "/compras/facturas/r1/pagos": pagosDeFacturaCompra({
        total: -29.28, pagado: -9.28, pendiente: -20, situacion: "AFavor", vencimientos: [{ numero: 1, fecha: "2026-12-20", importe: -29.28, pendiente: -20, vencido: false, remesaId: null, remesaNumero: null, remesaPagada: false }],
        pagos: [{ id: "m1", fecha: "2026-12-20", importe: -4.28, metodo: "Compensación", remesaNumero: null, compensadaCon: { id: "f1", numeroCompleto: "FC2026/00001" } }, { id: "m2", fecha: "2026-12-21", importe: -5, metodo: "Transferencia", remesaNumero: null }],
      }),
      "/compras/facturas/r1/compensables": { aFavor: true, saldo: 20, divisa: "EUR", facturas: [{ id: "f7", numeroCompleto: "FC2026/00007", numeroProveedor: "F-907", tipo: "Factura", fechaEmision: "2026-12-01", vencimiento: "2027-01-01", total: 50, saldo: 12 }] },
    });
    await screen.findByRole("heading", { name: /Factura rectificativa/ });
    expect(await screen.findByText("A favor")).toBeInTheDocument();
    pestana("Vencimientos y pagos");
    const pagos = screen.getByRole("table", { name: "Pagos de la factura" });
    expect(pagos).toHaveTextContent("Descontado de FC2026/00001");
    expect(pagos).toHaveTextContent("Reembolso. Transferencia");
    expect(screen.queryByRole("button", { name: "Modificar vencimientos" })).toBeNull();
    fireEvent.click(await screen.findByRole("button", { name: "Descontar de otra factura" }));
    expect(within(dialogo()).getByLabelText("Importe a descontar con F-907")).toHaveValue(12);
    expect(dialogo()).toHaveTextContent("Saldo a favor de la empresa: 20,00");
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Descontar" }));
    await waitFor(() => expect(mandado("/compras/facturas/r1/compensar")).toMatchObject({ facturas: [{ facturaId: "f7", importe: 12 }] }));

    pulsar("Registrar reembolso");
    expect(within(dialogo()).getByLabelText("Importe (€)")).toHaveValue(20);
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Registrar reembolso" }));
    await waitFor(() => expect(mandado("/compras/facturas/r1/reembolso")).toMatchObject({ importe: 20, metodo: "Transferencia" }));

    pulsar("Deshacer el descuento del 20/12/2026");
    expect(screen.getByRole("alertdialog")).toHaveTextContent("vuelven a quedar a favor de la empresa en esta factura y pendientes de pago en FC2026/00001");
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Deshacer" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/tesoreria/movimientos/m1"));
  });
});

describe("Las listas", () => {
  it("la de facturas las distingue y las filtra", async () => {
    montar("/facturas-compra", { "/compras/facturas": { hayMas: false, facturas: [facturaCompraEnLista(ABONO, { rectificativa: true, situacion: "Pagada", pendiente: 0 })] } });
    const fila = (await screen.findByText("FC2026/00002")).closest("tr")!;
    expect(fila).toHaveTextContent("Rectificativa");
    expect(fila).toHaveTextContent("Liquidada");
    poner("Documento", "Rectificativa");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/compras/facturas?rectificativas=true"));
  });

  it("los pagos enseñan aparte lo que deben los proveedores y lo saldan", async () => {
    montar("/pagos", {
      "/informes/cartera-pagos": {
        alaFecha: "2026-12-25", totalPendiente: 100, totalVencido: 0, vencimientos: [], totalAFavor: 20,
        aFavor: [{ gastoId: "r1", numero: "FC2026/00002", numeroFacturaProveedor: "R-1", concepto: "Cajas", proveedorNombre: "Cartonajes Norte SL", fecha: "2026-12-20", importe: 20, divisa: "EUR", importeDivisa: null }],
      },
      "/compras/facturas/r1/compensables": { aFavor: true, saldo: 20, divisa: "EUR", facturas: [] },
    });
    const zona = await screen.findByRole("region", { name: "Saldos a favor de la empresa" });
    expect(zona).toHaveTextContent("Cartonajes Norte SL");
    expect(screen.getByText(/A favor de la empresa: 20,00/)).toBeInTheDocument();
    pulsar("Registrar reembolso");
    fireEvent.click(within(dialogo()).getByRole("button", { name: "Registrar reembolso" }));
    await waitFor(() => expect(mandado("/compras/facturas/r1/reembolso")).toMatchObject({ importe: 20 }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    pulsar("Descontar de otra factura");
    expect(await within(dialogo()).findByText(/Sin otra factura pendiente de la que descontar 20,00/)).toBeInTheDocument();
  });

  it("la conciliación casa un abono del banco con lo que debe un proveedor", async () => {
    montar("/conciliacion", {
      "/tesoreria/conciliacion": { cuenta: "ES21", desde: null, hasta: null, saldoInicial: 0, saldoFinal: 20, apuntes: [{ fecha: "2026-12-22", importe: 20, concepto: "CARTONAJES NORTE", sugerencia: { tipo: "Reembolso", documentoId: "r1", documento: "R-1", pendiente: 20 } }] },
    });
    fireEvent.change(document.querySelector("textarea")!, { target: { value: "11" } });
    pulsar(/Analizar/);
    expect(await screen.findByText(/Reembolso del proveedor de/)).toBeInTheDocument();
    pulsar("Casar");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/facturas/r1/reembolso", { importe: 20, fecha: "2026-12-22", metodo: "Transferencia" }));
  });
});

describe("Lo que se escribe en una rectificativa", () => {
  it("la causa trae la clave y el método, y dice qué falta", () => {
    const r = rectificacionVacia();
    expect(faltaEnRectificacion(r)).toBe("Indica la causa de la rectificación.");
    expect(conCausa(r, "ErrorIva", false).metodo).toBe("Sustitucion");
    // Con líneas escritas o con una factura que no está registrada, el método no cambia.
    expect(conCausa(r, "ErrorIva", true).metodo).toBe("Diferencias");
    expect(conCausa({ ...r, facturas: [rectificadaSinRegistrar()] }, "ErrorIva", false).metodo).toBe("Diferencias");
    expect(faltaEnRectificacion({ ...r, causa: "ErrorIva" })).toBe("Indica la factura rectificada.");
    expect(faltaEnRectificacion({ ...r, causa: "Otra" })).toBe("Indica el motivo de la rectificación.");
    expect(faltaEnRectificacion({ ...r, causa: "DescuentoPosterior" })).toBe("Indica las facturas rectificadas o el periodo del descuento.");
    expect(faltaEnRectificacion({ ...r, causa: "DescuentoPosterior", desde: "2026-01-01", hasta: "2026-12-31" })).toBe("");
    expect(faltaEnRectificacion({ ...r, causa: "ErrorIva", facturas: [rectificadaSinRegistrar()] })).toBe("Indica el número y la fecha de la factura rectificada.");
    expect(causaDeCompra("CalidadMercancia")).toMatchObject({ clave: "R1", abona: "precio" });
  });

  it("el total de un abono se entiende en negativo; el de una rectificativa que suma, no", () => {
    const con = (cantidad: string) => ({ ...facturaCompraVacia(), totalFactura: "12,10", rectifica: rectificacionVacia(), lineas: [{ ...lineaDeFactura(), cantidad, precioUnitario: "10" }] });
    expect(totalEscrito(con("-1"))).toBe(-12.1);
    expect(totalEscrito(con("1"))).toBe(12.1);
    expect(totalEscrito({ ...con("-1"), rectifica: null })).toBe(12.1);
  });
});
