import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { Proveedores } from "./Proveedores";

// B0-6: la clave de retención en la ficha del proveedor.

const CLAVES = [
  { codigo: "G01", clave: "G", subclave: "01", modelo: 111, nombre: "Actividad profesional: tipo general" },
  { codigo: "H01", clave: "H", subclave: "01", modelo: 111, nombre: "Actividad agrícola o ganadera (2 %)" },
  { codigo: "ARR", clave: "ARR", subclave: "", modelo: 115, nombre: "Arrendamiento de inmueble urbano (modelo 115)" },
];
const PROVEEDORES = [
  { id: "pr1", nombre: "Inmuebles Centro SL", nifFiscal: "B12345674", nifIva: null, porcentajeIrpfDefecto: 19, claveRetencion: "ARR", codigo: null, email: null, poblacion: "", provincia: "", activo: true, esAcreedor: false },
  { id: "pr2", nombre: "Sin NIF SL", nifFiscal: null, nifIva: null, porcentajeIrpfDefecto: 0, claveRetencion: null, codigo: null, email: null, poblacion: "", provincia: "", activo: true, esAcreedor: false },
];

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

describe("Clave de retención del proveedor", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); put.mockReset(); });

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
});
