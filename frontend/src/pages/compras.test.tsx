import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Gastos } from "./Gastos";
import { Recepcion } from "./Recepcion";

const PROVEEDORES = [{ id: "pr1", nombre: "Suministros SL" }];
const IMPUESTOS = [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21 }];
const GASTOS = [{ id: "g1", proveedorId: "pr1", proveedorTexto: null, concepto: "Luz", fecha: "2026-12-01", baseImponible: 100, codigoIva: "IVA21", porcentajeIva: 21, cuotaIva: 21, porcentajeIrpf: 0, retencionIrpf: 0, total: 121, estado: "Registrado" }];
const BUZON = [{ id: "r1", origen: "Correo", fechaRecepcion: "2026-12-05T10:00:00Z", remitenteCorreo: "prov@x.es", asuntoCorreo: "Factura dic", nombreArchivo: "factura.pdf", tamanoBytes: 1024, estado: "Pendiente", proveedorId: null, proveedorTexto: "Suministros SL", numeroFactura: "F-1", fechaFactura: "2026-12-04", baseImponible: 50, codigoIva: "IVA21", porcentajeIrpf: 0, gastoId: null, motivoRechazo: null }];

function resp(datos: Record<string, unknown[]>) {
  return (ruta: string) => {
    if (ruta === "/proveedores") return Promise.resolve(PROVEEDORES);
    if (ruta === "/impuestos") return Promise.resolve(IMPUESTOS);
    return Promise.resolve(datos[ruta] ?? []);
  };
}
function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}

describe("Compras: gastos y recepción", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); });

  it("Gastos lista y muestra el proveedor y el total", async () => {
    get.mockImplementation(resp({ "/gastos": GASTOS }));
    montar(Gastos);
    expect(await screen.findByText("Suministros SL")).toBeInTheDocument();
    expect(screen.getByText("Luz")).toBeInTheDocument();
  });

  it("Recepción lista el buzón y abre la revisión para validar", async () => {
    get.mockImplementation(resp({ "/recepcion/facturas": BUZON }));
    post.mockResolvedValue({});
    montar(Recepcion);
    expect(await screen.findByText("factura.pdf")).toBeInTheDocument();
    fireEvent.click(screen.getByText("factura.pdf"));
    // La revisión precarga el nº de factura extraído.
    expect((await screen.findByLabelText("Nº factura") as HTMLInputElement).value).toBe("F-1");
    fireEvent.click(screen.getByText("Validar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/recepcion/facturas/r1/validar", expect.objectContaining({ numeroFactura: "F-1", baseImponible: 50 })));
  });
});
