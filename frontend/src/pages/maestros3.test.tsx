import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Agricultores } from "./Agricultores";

const DATOS: Record<string, unknown[]> = {
  "/agricultores": [{ id: "1", nombre: "Finca El Olivar", codigo: "A1", nifFiscal: "12345678Z", email: null, poblacion: "Jaén", provincia: "Jaén", porcentajeIrpfDefecto: 2, esSocio: true, numeroSocio: "007", activo: true }],
};

function montar(Componente: () => React.JSX.Element) {
  return render(
    <ProveedorToast>
      <Componente />
    </ProveedorToast>,
  );
}

describe("Maestros (lote 3): agricultores", () => {
  beforeEach(() => {
    get.mockReset();
    get.mockImplementation((ruta: string) => Promise.resolve(DATOS[ruta] ?? []));
  });

  it("Agricultores lista y marca socio", async () => {
    montar(Agricultores);
    expect(await screen.findByText("Finca El Olivar")).toBeInTheDocument();
    expect(screen.getByText(/Socio 007/)).toBeInTheDocument();
  });
});
