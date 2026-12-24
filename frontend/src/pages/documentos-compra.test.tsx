import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));

import { Gastos } from "./Gastos";
import { ComprasAgricultor } from "../components/ComprasAgricultor";
import { documentoPara, referenciaDocumento } from "../lib/documentosCompra";

// T7d3a: recibo de compensación al agricultor del REAGP y autofactura al proveedor con acuerdo de autofacturación. La
// empresa los expide con su serie al registrar la compra, los imprime y anota la firma del titular o la conformidad.

const proveedor = { codigo: null, email: null, nifIva: null, calle: "Camí de la Mar, 4", codigoPostal: "46470", provincia: "Valencia", pais: "ES", activo: true, esAcreedor: false };
const PROVEEDORES = [
  { ...proveedor, id: "pa", nombre: "Joaquín Pérez Lloret", nifFiscal: "11111111H", poblacion: "Catarroja", porcentajeIrpfDefecto: 2, claveRetencion: "H01", regimenIva: "Agricultura", codigoIvaDefecto: "REAGP12" },
  { ...proveedor, id: "ps", nombre: "SAT Hortícola del Turia", nifFiscal: "F46123451", poblacion: "Silla", porcentajeIrpfDefecto: 0, claveRetencion: null, regimenIva: "General", codigoIvaDefecto: "IVA4", autofacturacionDesde: "2026-01-01" },
  { ...proveedor, id: "pn", nombre: "Suministros Turia SL", nifFiscal: "B12345674", poblacion: "Valencia", porcentajeIrpfDefecto: 0, claveRetencion: null, regimenIva: "General", codigoIvaDefecto: "IVA21" },
];
const TIPOS_IVA = [
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21, clase: "Ordinario", activo: true },
  { codigo: "IVA4", nombre: "IVA superreducido", porcentaje: 4, clase: "Ordinario", activo: true },
  { codigo: "REAGP12", nombre: "REAGP agrícola", porcentaje: 12, clase: "AgriculturaCompensacion", activo: true },
];
const RECIBO = {
  id: "g1", proveedorId: "pa", proveedorTexto: "Joaquín Pérez Lloret", concepto: "Naranja navelina", fecha: "2026-03-10",
  baseImponible: 1200, codigoIva: "REAGP12", porcentajeIva: 12, cuotaIva: 144, porcentajeIrpf: 2, retencionIrpf: 24, total: 1320,
  estado: "Registrado", numeroFacturaProveedor: "RC2026/000001", proveedorNif: "11111111H", claveRetencion: "H01",
  documentoExpedido: "ReciboCompensacion", lugarOperacion: "Almacén de la cooperativa", firmadoEn: null,
};
const AUTOFACTURA = {
  ...RECIBO, id: "g2", proveedorId: "ps", proveedorTexto: "SAT Hortícola del Turia", concepto: "Tomate de industria", baseImponible: 2400,
  codigoIva: "IVA4", porcentajeIva: 4, cuotaIva: 96, porcentajeIrpf: 0, retencionIrpf: 0, total: 2496, numeroFacturaProveedor: "AF2026/000001",
  proveedorNif: "F46123451", claveRetencion: null, documentoExpedido: "Autofactura", lugarOperacion: "Silla", firmadoEn: "2026-03-12",
};
const NORMAL = {
  ...RECIBO, id: "g3", proveedorId: "pn", proveedorTexto: "Suministros Turia SL", concepto: "Cajas de cartón", baseImponible: 100, codigoIva: "IVA21",
  porcentajeIva: 21, cuotaIva: 21, porcentajeIrpf: 0, retencionIrpf: 0, total: 121, numeroFacturaProveedor: "FV-77", proveedorNif: "B12345674",
  claveRetencion: null, documentoExpedido: null, lugarOperacion: null, firmadoEn: null,
};

function resp(gastos: unknown[]) {
  return (ruta: string) => {
    const datos: Record<string, unknown> = { "/gastos": gastos, "/proveedores": PROVEEDORES, "/tipos-iva": TIPOS_IVA };
    return Promise.resolve(datos[ruta] ?? []);
  };
}
const montar = () => render(<ProveedorToast><Gastos /></ProveedorToast>);
const cambiar = (etiqueta: string, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });

describe("Qué documento expide la empresa", () => {
  it("recibo al agricultor del REAGP y autofactura desde la fecha del acuerdo", () => {
    expect(documentoPara({ regimenIva: "Agricultura" }, "2026-03-10")).toBe("ReciboCompensacion");
    expect(documentoPara({ regimenIva: "General", autofacturacionDesde: "2026-01-01" }, "2026-01-01")).toBe("Autofactura");
    expect(documentoPara({ regimenIva: "General", autofacturacionDesde: "2026-01-01" }, "2025-12-31")).toBeNull();
    expect(documentoPara({ regimenIva: "General" }, "2026-03-10")).toBeNull();
    expect(documentoPara(undefined, "2026-03-10")).toBeNull();
  });

  it("referencia corta del número en las listas", () => {
    expect(referenciaDocumento("ReciboCompensacion", "RC2026/000001")).toBe("Recibo RC2026/000001");
    expect(referenciaDocumento("Autofactura", "AF2026/000001")).toBe("Autofra. AF2026/000001");
    expect(referenciaDocumento(null, "FV-77")).toBe("Fra. FV-77");
    expect(referenciaDocumento(null, null)).toBe("");
  });
});

describe("Gastos con recibo de compensación o autofactura", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); put.mockReset(); del.mockReset(); archivo.mockReset(); });

  it("al comprar al agricultor del REAGP no se teclea nº: lo pone la serie, y viaja el lugar de la entrega", async () => {
    get.mockImplementation(resp([]));
    post.mockResolvedValue(RECIBO);
    montar();
    fireEvent.click(await screen.findByText("+ Nuevo gasto"));
    await waitFor(() => expect(screen.getAllByRole("option", { name: "Joaquín Pérez Lloret" }).length).toBeGreaterThan(0));
    cambiar("Concepto", "Naranja navelina");
    cambiar("Proveedor", "pa");

    expect((screen.getByLabelText("Documento") as HTMLInputElement).value).toBe("Recibo de compensación");
    expect(screen.queryByLabelText("Nº factura del proveedor")).toBeNull();
    expect(screen.getByLabelText("Precio (€)")).toBeInTheDocument();
    expect(screen.getByLabelText("Compensación")).toBeInTheDocument();
    expect(screen.getByLabelText("Fecha de la compra")).toBeInTheDocument();
    cambiar("Precio (€)", "1200");
    cambiar("Lugar de la entrega", "Almacén de la cooperativa");
    fireEvent.click(screen.getByText("Registrar gasto"));

    await waitFor(() => expect(post).toHaveBeenCalledWith("/gastos", expect.objectContaining({
      proveedorId: "pa", numeroFacturaProveedor: null, lugarOperacion: "Almacén de la cooperativa",
    })));
    expect(await screen.findByText(/recibo de compensación RC2026\/000001/)).toBeInTheDocument();
  });

  it("con acuerdo de autofacturación expide la autofactura solo desde su fecha", async () => {
    get.mockImplementation(resp([]));
    montar();
    fireEvent.click(await screen.findByText("+ Nuevo gasto"));
    await waitFor(() => expect(screen.getAllByRole("option", { name: "SAT Hortícola del Turia" }).length).toBeGreaterThan(0));
    cambiar("Proveedor", "ps");
    cambiar("Fecha de la compra", "2026-02-01");
    expect((screen.getByLabelText("Documento") as HTMLInputElement).value).toBe("Autofactura");
    expect(screen.getByLabelText("Base (€)")).toBeInTheDocument();

    cambiar("Fecha de la compra", "2025-12-31");
    expect(screen.queryByLabelText("Documento")).toBeNull();
    expect(screen.getByLabelText("Nº factura del proveedor")).toBeInTheDocument();
    expect(screen.queryByLabelText("Lugar de la entrega")).toBeNull();
  });

  it("la lista marca los documentos sin firmar y el filtro los separa", async () => {
    get.mockImplementation(resp([RECIBO, AUTOFACTURA, NORMAL]));
    montar();
    expect(await screen.findByText("Recibo RC2026/000001")).toBeInTheDocument();
    expect(screen.getByText("Autofra. AF2026/000001")).toBeInTheDocument();
    expect(screen.getByText("Fra. FV-77")).toBeInTheDocument();
    expect(screen.getAllByText("Sin firmar")).toHaveLength(1);

    cambiar("Tipo de documento", "SinFirmar");
    expect(screen.getByText("Naranja navelina")).toBeInTheDocument();
    expect(screen.queryByText("Tomate de industria")).toBeNull();
    expect(screen.queryByText("Cajas de cartón")).toBeNull();

    cambiar("Tipo de documento", "Autofactura");
    expect(screen.getByText("Tomate de industria")).toBeInTheDocument();
    expect(screen.queryByText("Naranja navelina")).toBeNull();
  });

  it("en el detalle se anota la firma del titular con su fecha y se imprime el recibo", async () => {
    get.mockImplementation(resp([RECIBO]));
    post.mockResolvedValue({ ...RECIBO, firmadoEn: "2026-03-12" });
    archivo.mockResolvedValue(new Blob(["%PDF"], { type: "application/pdf" }));
    const crear = vi.fn(() => "blob:recibo");
    Object.assign(URL, { createObjectURL: crear, revokeObjectURL: vi.fn() });
    const descarga = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => {});
    montar();
    fireEvent.click(await screen.findByText("Naranja navelina"));

    expect(screen.getByText("Pendiente de la firma del titular")).toBeInTheDocument();
    expect(screen.getByText("Lugar de la entrega: Almacén de la cooperativa")).toBeInTheDocument();
    cambiar("Fecha de la firma", "2026-03-12");
    fireEvent.click(screen.getByText("Registrar firma"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/gastos/g1/firma", { fecha: "2026-03-12" }));
    expect(await screen.findByText("Firmado por el titular")).toBeInTheDocument();
    expect(screen.getByText("Quitar firma")).toBeInTheDocument();

    fireEvent.click(screen.getByText("Imprimir recibo"));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/gastos/g1/pdf"));
    expect(crear).toHaveBeenCalled();
    expect(descarga).toHaveBeenCalled();
    descarga.mockRestore();
  });

  it("la autofactura aceptada se puede desanotar", async () => {
    get.mockImplementation(resp([AUTOFACTURA]));
    del.mockResolvedValue({ ...AUTOFACTURA, firmadoEn: null });
    montar();
    fireEvent.click(await screen.findByText("Tomate de industria"));

    expect(screen.getByText("Aceptada por el proveedor")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Quitar firma"));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/gastos/g2/firma"));
    expect(await screen.findByText("Registrar conformidad")).toBeInTheDocument();
  });

  it("al editar un recibo el número y la fecha quedan fijos y no viajan; sí el lugar", async () => {
    get.mockImplementation(resp([RECIBO]));
    put.mockResolvedValue({ ...RECIBO, lugarOperacion: "Puerto de Catarroja" });
    montar();
    fireEvent.click(await screen.findByText("Naranja navelina"));
    fireEvent.click(screen.getByText("Editar"));

    expect((screen.getByLabelText("Nº del recibo") as HTMLInputElement).disabled).toBe(true);
    expect((screen.getByLabelText("Fecha") as HTMLInputElement).disabled).toBe(true);
    cambiar("Lugar de la entrega", "Puerto de Catarroja");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(put).toHaveBeenCalled());
    const [ruta, cuerpo] = put.mock.calls[0] as [string, Record<string, unknown>];
    expect(ruta).toBe("/gastos/g1");
    expect(cuerpo).toMatchObject({ concepto: "Naranja navelina", lugarOperacion: "Puerto de Catarroja" });
    expect(cuerpo).not.toHaveProperty("fecha");
    expect(cuerpo).not.toHaveProperty("numeroFacturaProveedor");
  });
});

describe("Pestaña de compras del agricultor", () => {
  beforeEach(() => { get.mockReset(); archivo.mockReset(); });
  afterEach(() => vi.restoreAllMocks());

  const ANULADO = { ...RECIBO, id: "g4", concepto: "Caqui", numeroFacturaProveedor: "RC2026/000002", estado: "Anulado", baseImponible: 500, cuotaIva: 60, retencionIrpf: 10, total: 550 };

  it("lista sus recibos con la firma, suma sin las anuladas y filtra los sin firmar", async () => {
    get.mockResolvedValue({ elementos: [RECIBO, { ...RECIBO, id: "g5", concepto: "Mandarina", numeroFacturaProveedor: "RC2026/000003", firmadoEn: "2026-03-15" }, ANULADO], total: 3 });
    render(<ComprasAgricultor proveedorId="pa" reagp />);

    expect(await screen.findByText("Recibo RC2026/000001")).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith("/gastos/buscar?proveedorId=pa&tamanoPagina=200");
    const tabla = screen.getByRole("table");
    expect(within(tabla).getByText("Compensación")).toBeInTheDocument();
    expect(within(tabla).getByText("Sin firmar")).toBeInTheDocument();
    const pie = tabla.querySelector("tfoot")!;
    expect(pie.textContent).toContain("2.640,00");

    fireEvent.click(screen.getByText("Solo recibos sin firmar"));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/gastos/buscar?proveedorId=pa&tamanoPagina=200&sinFirmar=true"));
  });

  it("en régimen general habla de IVA y de conformidad", async () => {
    get.mockResolvedValue({ elementos: [{ ...AUTOFACTURA, firmadoEn: null }], total: 1 });
    render(<ComprasAgricultor proveedorId="ps" reagp={false} />);

    expect(await screen.findByText("Autofra. AF2026/000001")).toBeInTheDocument();
    expect(screen.getByText("IVA")).toBeInTheDocument();
    expect(screen.getByText("Sin conformidad")).toBeInTheDocument();
    expect(screen.getByText("Solo autofacturas sin conformidad")).toBeInTheDocument();
  });
});
