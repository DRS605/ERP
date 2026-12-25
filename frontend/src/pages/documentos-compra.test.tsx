import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";

const { get, archivo } = vi.hoisted(() => ({ get: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, archivo } }));

import { ComprasAgricultor } from "../components/ComprasAgricultor";
import { documentoPara, referenciaDocumento } from "../lib/documentosCompra";

// T7d3a: recibo de compensación al agricultor del REAGP y autofactura al proveedor con acuerdo de autofacturación. La
// empresa los expide con su serie al registrar la compra, los imprime y anota la firma del titular o la conformidad.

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
