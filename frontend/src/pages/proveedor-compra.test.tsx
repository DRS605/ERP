import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { Gastos } from "./Gastos";
import { PedidosCompra } from "./PedidosCompra";
import { lineaCompra, pedidoCompra, rutasDePedidos } from "../lib/pedidosCompra.fixture";
import { ivaDeCompra } from "../lib/regimenIva";

// T5a: el gasto y el pedido de compra toman de la ficha del proveedor su IVA, su retención y sus condiciones de compra.

const TIPOS_IVA = [
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21, clase: "Ordinario", activo: true },
  { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10, clase: "Ordinario", activo: true },
  { codigo: "INTRA", nombre: "Adquisición intracomunitaria", porcentaje: 0, clase: "Intracomunitario", activo: true },
  { codigo: "REAGP105", nombre: "REAGP ganadería y pesca", porcentaje: 10.5, clase: "AgriculturaCompensacion", activo: true },
  { codigo: "REAGP12", nombre: "REAGP agrícola", porcentaje: 12, clase: "AgriculturaCompensacion", activo: true },
  { codigo: "EXPORT", nombre: "Exportación", porcentaje: 0, clase: "Exportacion", activo: true },
];
const base = { codigo: null, email: null, poblacion: "", provincia: "", activo: true, esAcreedor: false, porcentajeIrpfDefecto: 0, claveRetencion: null };
const PROVEEDORES = [
  { ...base, id: "p1", nombre: "Transportes Reducido SL", nifFiscal: "B12345674", regimenIva: "General", codigoIvaDefecto: "IVA10" },
  { ...base, id: "p2", nombre: "Maschinen GmbH", nifFiscal: null, nifIva: "DE123456789", regimenIva: "Intracomunitario", codigoIvaDefecto: null },
  { ...base, id: "p3", nombre: "Asesoría Gómez", nifFiscal: "12345678Z", regimenIva: "General", codigoIvaDefecto: null, porcentajeIrpfDefecto: 15, claveRetencion: "G01" },
  {
    ...base, id: "p4", nombre: "Cartonajes Norte SL", nifFiscal: "B22222228", regimenIva: "General", codigoIvaDefecto: null,
    portes: "Debidos", incoterm: "EXW", transportistaHabitualId: "tr1", plazoEntregaDias: 7, pedidoMinimo: 300, observacionesDocumentos: "Palets europeos",
  },
];

function respuesta(extra: Record<string, unknown> = {}) {
  return (ruta: string) => {
    const datos: Record<string, unknown> = {
      "/proveedores": PROVEEDORES,
      "/tipos-iva": TIPOS_IVA,
      "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21 }],
      "/transportistas": [{ id: "tr1", nombre: "Logística Norte", activo: true }, { id: "tr2", nombre: "Exprés Levante", activo: true }],
      ...extra,
    };
    return Promise.resolve(datos[ruta] ?? []);
  };
}
function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}
const cambiar = (etiqueta: string, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });

beforeEach(() => {
  get.mockReset();
  post.mockReset();
  get.mockImplementation(respuesta());
  post.mockResolvedValue({});
});

describe("IVA de compra según la ficha del proveedor", () => {
  it("sigue la misma regla que el servidor", () => {
    expect(ivaDeCompra({ regimenIva: "General", codigoIvaDefecto: null }, TIPOS_IVA)).toBeNull();
    expect(ivaDeCompra({ regimenIva: "General", codigoIvaDefecto: "iva10" }, TIPOS_IVA)).toBe("IVA10");
    expect(ivaDeCompra({ regimenIva: "Intracomunitario", codigoIvaDefecto: null }, TIPOS_IVA)).toBe("INTRA");
    expect(ivaDeCompra({ regimenIva: "Intracomunitario", codigoIvaDefecto: "IVA21" }, TIPOS_IVA)).toBe("INTRA");
    expect(ivaDeCompra({ regimenIva: "Agricultura", codigoIvaDefecto: null }, TIPOS_IVA)).toBe("REAGP12");
    expect(ivaDeCompra({ regimenIva: "Agricultura", codigoIvaDefecto: "REAGP105" }, TIPOS_IVA)).toBe("REAGP105");
  });

  it("el gasto toma el IVA de la ficha o de su régimen, y la retención del proveedor (también un 0)", async () => {
    get.mockImplementation(respuesta({ "/gastos": [] }));
    montar(Gastos);
    fireEvent.click(await screen.findByText("+ Nuevo gasto"));
    await screen.findByRole("option", { name: "INTRA · Adquisición intracomunitaria" });
    // Los tipos que solo sirven para vender no se ofrecen en un gasto.
    expect(screen.queryByRole("option", { name: /^EXPORT/ })).not.toBeInTheDocument();
    const iva = () => (screen.getByLabelText("IVA") as HTMLSelectElement).value;
    const irpf = () => (screen.getByLabelText("IRPF (%)") as HTMLInputElement).value;

    cambiar("Proveedor", "p1");
    expect(iva()).toBe("IVA10");
    cambiar("Proveedor", "p2");
    expect(iva()).toBe("INTRA");
    cambiar("Proveedor", "p3");
    expect(iva()).toBe("IVA21");
    expect(irpf()).toBe("15");
    cambiar("Proveedor", "p1");
    expect(irpf()).toBe("0");

    cambiar("Proveedor", "p2");
    cambiar("Concepto", "Torno");
    cambiar("Base (€)", "1000");
    fireEvent.click(screen.getByText("Registrar gasto"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/gastos", expect.objectContaining({ proveedorId: "p2", codigoIva: "INTRA", porcentajeIrpf: 0 })));
  });
});

describe("Factura de un pedido de compra", () => {
  it("al facturar enseña la base y la cuota de cada tipo antes de registrar", async () => {
    const pedido = pedidoCompra({
      id: "pc2", numeroCompleto: "PC2026/00002", estado: "Recibido", proveedorId: "p2", proveedorTexto: "Maschinen GmbH", recibidoCompleto: true, conMovimiento: true,
      lineas: [lineaCompra("l1", "Torno", { cantidad: 1, precioUnitario: 1000, importe: 1000, cantidadRecibida: 1, pendienteRecibir: 0, conMovimiento: true })],
    });
    get.mockImplementation(respuesta({
      ...rutasDePedidos(pedido),
      "/compras/pedidos/pc2/propuesta-factura": {
        porcentajeIrpf: 0, base: 1000, cuota: 164.5,
        impuestos: [
          { codigoIva: "IVA21", nombre: "IVA general", porcentaje: 21, base: 700, cuota: 147 },
          { codigoIva: "IVA10", nombre: "IVA reducido", porcentaje: 10, base: 175, cuota: 17.5 },
          { codigoIva: "IVA0", nombre: "Exento", porcentaje: 0, base: 125, cuota: 0 },
        ],
      },
      "/compras/pedidos/pc2/propuesta-factura?codigoIva=INTRA": { porcentajeIrpf: 0, base: 1000, cuota: 0, impuestos: [{ codigoIva: "INTRA", nombre: "Adquisición intracomunitaria", porcentaje: 0, base: 1000, cuota: 0 }] },
    }));
    post.mockResolvedValue({ ...pedido, estado: "Facturado", situacion: "Facturado", hayQueFacturar: false });
    montar(PedidosCompra);
    fireEvent.click(await screen.findByText("PC2026/00002"));
    fireEvent.click(await screen.findByRole("button", { name: "Facturar" }));
    const iva = await screen.findByLabelText("IVA") as HTMLSelectElement;
    expect(iva.selectedOptions[0].text).toBe("Según pedido");
    const tabla = await screen.findByRole("table", { name: "Impuestos de la factura" });
    expect(within(tabla).getByRole("row", { name: /IVA general \(21%\)/ })).toHaveTextContent("147,00");
    expect(within(tabla).getByRole("row", { name: /Total de la factura/ })).toHaveTextContent(/1\.?164,50/);
    expect(screen.getByRole("note")).toHaveTextContent("3 gastos");
    // La retención se descuenta tipo a tipo, como al registrar.
    cambiar("IRPF, %", "15");
    expect(within(tabla).getByRole("row", { name: /Retención IRPF/ })).toHaveTextContent("150,00");
    // Con un tipo fijado, todo va con él.
    cambiar("IVA", "INTRA");
    await waitFor(() => expect(screen.queryByRole("note")).not.toBeInTheDocument());
    cambiar("IVA", "");
    cambiar("IRPF, %", "0");
    await screen.findByRole("note");
    fireEvent.click(screen.getByText("Registrar factura"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos/pc2/facturar", expect.objectContaining({ codigoIva: null, porcentajeIrpf: 0 })));
    expect(await screen.findByText("Pedido facturado: 3 gastos, uno por tipo de IVA.")).toBeInTheDocument();
  });
});
