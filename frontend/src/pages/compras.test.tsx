import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Recepcion } from "./Recepcion";

const PROVEEDORES = [{ id: "pr1", nombre: "Suministros SL" }];
const IMPUESTOS = [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21 }];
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

describe("Buzón de facturas", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); });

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
