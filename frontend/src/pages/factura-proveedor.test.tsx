import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { Gastos } from "./Gastos";
import { Proveedores } from "./Proveedores";
import { PedidosCompra } from "./PedidosCompra";
import { lineaCompra, pedidoCompra, rutasDePedidos } from "../lib/pedidosCompra.fixture";

// B0-6: nº y NIF de la factura del proveedor y clave de retención en gastos, proveedores y pedidos.

const CLAVES = [
  { codigo: "G01", clave: "G", subclave: "01", modelo: 111, nombre: "Actividad profesional: tipo general" },
  { codigo: "H01", clave: "H", subclave: "01", modelo: 111, nombre: "Actividad agrícola o ganadera (2 %)" },
  { codigo: "ARR", clave: "ARR", subclave: "", modelo: 115, nombre: "Arrendamiento de inmueble urbano (modelo 115)" },
];
const PROVEEDORES = [
  { id: "pr1", nombre: "Inmuebles Centro SL", nifFiscal: "B12345674", nifIva: null, porcentajeIrpfDefecto: 19, claveRetencion: "ARR", codigo: null, email: null, poblacion: "", provincia: "", activo: true, esAcreedor: false },
  { id: "pr2", nombre: "Sin NIF SL", nifFiscal: null, nifIva: null, porcentajeIrpfDefecto: 0, claveRetencion: null, codigo: null, email: null, poblacion: "", provincia: "", activo: true, esAcreedor: false },
];
const GASTO = {
  id: "g1", proveedorId: "pr1", proveedorTexto: "Inmuebles Centro SL", concepto: "Alquiler marzo", fecha: "2026-03-01",
  baseImponible: 1000, codigoIva: "IVA21", porcentajeIva: 21, cuotaIva: 210, porcentajeIrpf: 19, retencionIrpf: 190, total: 1020,
  estado: "Registrado", numeroFacturaProveedor: "ALQ-3", proveedorNif: "B12345674", claveRetencion: "ARR",
};

function resp(extra: Record<string, unknown> = {}) {
  return (ruta: string) => {
    const datos: Record<string, unknown> = {
      "/proveedores": PROVEEDORES,
      "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21 }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10 }],
      "/impuestos/claves-retencion": CLAVES,
      ...extra,
    };
    return Promise.resolve(datos[ruta] ?? []);
  };
}
function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}
const cambiar = (etiqueta: string, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });

describe("Factura del proveedor y clave de retención", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); put.mockReset(); });

  it("la lista de gastos muestra el nº de la factura y el NIF del proveedor", async () => {
    get.mockImplementation(resp({ "/gastos": [GASTO] }));
    montar(Gastos);
    expect(await screen.findByText("Fra. ALQ-3")).toBeInTheDocument();
    expect(screen.getByText("B12345674")).toBeInTheDocument();
  });

  it("al elegir un proveedor de ficha se toman su NIF, su IRPF y su clave, y viajan con el gasto", async () => {
    get.mockImplementation(resp({ "/gastos": [] }));
    post.mockResolvedValue({});
    montar(Gastos);
    fireEvent.click(await screen.findByText("+ Nuevo gasto"));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/impuestos/claves-retencion"));
    cambiar("Concepto", "Alquiler marzo");
    cambiar("Proveedor", "pr1");
    cambiar("Base (€)", "1000");
    cambiar("Nº factura del proveedor", "ALQ-3");

    const nif = screen.getByLabelText("NIF del proveedor") as HTMLInputElement;
    expect(nif.value).toBe("B12345674");
    expect(nif.disabled).toBe(true);
    expect((screen.getByLabelText("IRPF (%)") as HTMLInputElement).value).toBe("19");
    expect((screen.getByLabelText("Clave de retención") as HTMLSelectElement).value).toBe("ARR");

    fireEvent.click(screen.getByText("Registrar gasto"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/gastos", expect.objectContaining({
      proveedorId: "pr1", numeroFacturaProveedor: "ALQ-3", proveedorNif: "B12345674", porcentajeIrpf: 19, claveRetencion: "ARR",
    })));
  });

  it("con proveedor de texto libre se teclea el NIF y sin IRPF no hay clave", async () => {
    get.mockImplementation(resp({ "/gastos": [] }));
    post.mockResolvedValue({});
    montar(Gastos);
    fireEvent.click(await screen.findByText("+ Nuevo gasto"));
    cambiar("Concepto", "Taxi");
    cambiar("Nombre del proveedor", "Taxi Pepe");
    cambiar("NIF del proveedor", "12345678Z");
    cambiar("Base (€)", "10");
    expect(screen.queryByLabelText("Clave de retención")).toBeNull();

    fireEvent.click(screen.getByText("Registrar gasto"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/gastos", expect.objectContaining({
      proveedorId: null, proveedorTexto: "Taxi Pepe", proveedorNif: "12345678Z", claveRetencion: null,
    })));
  });

  it("editar un gasto envía solo los datos de la factura (PUT parcial)", async () => {
    get.mockImplementation(resp({ "/gastos": [GASTO] }));
    put.mockResolvedValue({ ...GASTO, numeroFacturaProveedor: "ALQ-3B" });
    montar(Gastos);
    fireEvent.click(await screen.findByText("Alquiler marzo"));
    fireEvent.click(await screen.findByText("Editar"));
    cambiar("Nº factura del proveedor", "ALQ-3B");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(put).toHaveBeenCalled());
    const [ruta, cuerpo] = put.mock.calls[0] as [string, Record<string, unknown>];
    expect(ruta).toBe("/gastos/g1");
    expect(cuerpo).toEqual({ concepto: "Alquiler marzo", fecha: "2026-03-01", numeroFacturaProveedor: "ALQ-3B", proveedorNif: "B12345674", claveRetencion: "ARR", formaPagoId: null });
  });

  it("la ficha del proveedor guarda la clave de retención", async () => {
    get.mockImplementation(resp());
    put.mockResolvedValue({});
    montar(Proveedores);
    fireEvent.doubleClick(await screen.findByText("Sin NIF SL"));
    fireEvent.click(screen.getByRole("tab", { name: "Fiscal" }));
    await waitFor(() => expect(screen.getAllByRole("option", { name: /H01/ }).length).toBeGreaterThan(0));
    cambiar("Clave de retención", "H01");
    fireEvent.click(screen.getByText("Guardar"));

    await waitFor(() => expect(put).toHaveBeenCalledWith("/proveedores/pr2", expect.objectContaining({ claveRetencion: "H01" })));
  });

  it("facturar un pedido pide el nº y la fecha de la factura del proveedor", async () => {
    const pedido = pedidoCompra({ estado: "Recibido", proveedorId: "pr1", proveedorTexto: "Inmuebles Centro SL", recibidoCompleto: true, conMovimiento: true, lineas: [lineaCompra("l1", "Cajas", { cantidadRecibida: 10, pendienteRecibir: 0, conMovimiento: true })] });
    get.mockImplementation(resp({ ...rutasDePedidos(pedido), "/proveedores/pr1": PROVEEDORES[0], "/compras/pedidos/pc1/propuesta-factura": { base: 100, cuota: 21, impuestos: [{ codigoIva: "IVA21", nombre: "IVA general", porcentaje: 21, base: 100, cuota: 21 }] } }));
    post.mockResolvedValue({ ...pedido, estado: "Facturado" });
    montar(PedidosCompra);
    fireEvent.click(await screen.findByText("PC2026/00001"));
    fireEvent.click(await screen.findByRole("button", { name: "Facturar" }));
    await screen.findByLabelText("Nº factura del proveedor");
    cambiar("Nº factura del proveedor", "E-7781");
    cambiar("Fecha de la factura", "2026-03-20");
    // La retención se propone de la ficha del proveedor (19 %).
    await waitFor(() => expect(screen.getByLabelText("IRPF, %")).toHaveValue(19));
    cambiar("IVA", "IVA10");
    fireEvent.click(screen.getByText("Registrar factura"));

    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos/pc1/facturar", {
      codigoIva: "IVA10", porcentajeIrpf: 19, numeroFacturaProveedor: "E-7781", fechaFactura: "2026-03-20", sinConceptos: [],
    }));
  });
});
