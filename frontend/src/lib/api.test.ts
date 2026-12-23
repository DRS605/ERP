import { describe, it, expect, vi } from "vitest";
import { crearApi, ApiError, escucharAvisos, leerAvisos } from "./api";

function respuestaJson(datos: unknown, ok = true, status = 200): Response {
  return {
    ok,
    status,
    headers: new Headers({ "content-type": "application/json" }),
    json: async () => datos,
    text: async () => JSON.stringify(datos),
  } as unknown as Response;
}

describe("cliente API", () => {
  it("añade el token Bearer y serializa el cuerpo en POST", async () => {
    const fetchFn = vi.fn().mockResolvedValue(respuestaJson({ id: 1 }));
    const api = crearApi(fetchFn, () => "tok123");

    const r = await api.post<{ id: number }>("/clientes", { nombre: "X" });

    expect(r.id).toBe(1);
    const [ruta, init] = fetchFn.mock.calls[0];
    expect(ruta).toBe("/clientes");
    expect(init.method).toBe("POST");
    expect(init.headers["Authorization"]).toBe("Bearer tok123");
    expect(init.headers["Content-Type"]).toBe("application/json");
    expect(init.body).toBe(JSON.stringify({ nombre: "X" }));
  });

  it("no añade Authorization si no hay token", async () => {
    const fetchFn = vi.fn().mockResolvedValue(respuestaJson([]));
    const api = crearApi(fetchFn, () => null);
    await api.get("/facturas");
    expect(fetchFn.mock.calls[0][1].headers["Authorization"]).toBeUndefined();
  });

  it("lanza ApiError con el title del problema y el status", async () => {
    const fetchFn = vi.fn().mockResolvedValue(respuestaJson({ title: "No autorizado" }, false, 401));
    const api = crearApi(fetchFn, () => null);
    await expect(api.get("/facturas")).rejects.toMatchObject({ message: "No autorizado", status: 401 });
    await expect(api.get("/facturas")).rejects.toBeInstanceOf(ApiError);
  });

  it("lleva el código de error del dominio y envía cabeceras extra", async () => {
    const fetchFn = vi.fn().mockResolvedValue(respuestaJson({ title: "Supera el límite", codigo: "riesgo.superado" }, false, 409));
    const api = crearApi(fetchFn, () => "t");
    await expect(api.post("/pedidos-venta/1/confirmar", undefined, { "X-Forzar-Riesgo": "true" })).rejects.toMatchObject({
      status: 409,
      codigo: "riesgo.superado",
    });
    expect(fetchFn.mock.calls[0][1].headers["X-Forzar-Riesgo"]).toBe("true");
    expect(fetchFn.mock.calls[0][1].headers["Authorization"]).toBe("Bearer t");
  });

  it("una dirección que no existe es un error aunque el servidor conteste con la página", async () => {
    const fetchFn = vi.fn().mockResolvedValue({ ok: true, status: 200, headers: new Headers({ "content-type": "text/html" }), text: async () => "<!doctype html>" });
    const api = crearApi(fetchFn as never, () => null);
    await expect(api.get("/pedidos-venta/no-es-un-id")).rejects.toMatchObject({ message: "No existe lo que se busca.", status: 404 });
  });

  it("devuelve undefined en 204 sin intentar parsear", async () => {
    const fetchFn = vi.fn().mockResolvedValue({
      ok: true,
      status: 204,
      headers: new Headers(),
      json: async () => {
        throw new Error("no debería llamarse");
      },
    } as unknown as Response);
    const api = crearApi(fetchFn, () => "t");
    await expect(api.del("/x/1")).resolves.toBeUndefined();
  });
  it("archivo descarga un PDF con la sesión y devuelve el Blob; si falla, el motivo del servidor", async () => {
    const pdf = new Blob(["%PDF-1.7"], { type: "application/pdf" });
    const fetchFn = vi.fn().mockResolvedValueOnce({ ok: true, status: 200, headers: new Headers({ "content-type": "application/pdf" }), blob: async () => pdf } as unknown as Response);
    const api = crearApi(fetchFn, () => "tok");
    expect(await api.archivo("/sujetos/mandatos/m1/pdf")).toBe(pdf);
    expect(fetchFn.mock.calls[0][1].headers["Authorization"]).toBe("Bearer tok");

    fetchFn.mockResolvedValueOnce(respuestaJson({ title: "El mandato no existe.", codigo: "mandato.no_encontrado" }, false, 404));
    await expect(api.archivo("/sujetos/mandatos/x/pdf")).rejects.toMatchObject({ message: "El mandato no existe.", status: 404, codigo: "mandato.no_encontrado" });
  });

  it("avisa a quien escucha de los avisos de una operación hecha (X-Avisos) y no de los de un error", async () => {
    const recibidos: string[][] = [];
    const baja = escucharAvisos((a) => recibidos.push(a));
    const cabecera = encodeURIComponent(JSON.stringify(["El proveedor X tiene un aviso en compras: portes.", ""]));
    const fetchFn = vi
      .fn()
      .mockResolvedValueOnce({ ok: true, status: 204, headers: new Headers({ "X-Avisos": cabecera }), json: async () => null } as unknown as Response)
      .mockResolvedValueOnce({
        ok: false, status: 409, headers: new Headers({ "content-type": "application/json", "X-Avisos": cabecera }),
        json: async () => ({ title: "Bloqueado" }),
      } as unknown as Response)
      .mockResolvedValueOnce(respuestaJson({ id: 1 }));
    const api = crearApi(fetchFn, () => "t");

    await api.del("/x/1");
    await expect(api.post("/x", {})).rejects.toBeInstanceOf(ApiError);
    await api.get("/x");
    expect(recibidos).toEqual([["El proveedor X tiene un aviso en compras: portes."]]);

    baja();
    fetchFn.mockResolvedValueOnce({ ok: true, status: 204, headers: new Headers({ "X-Avisos": cabecera }), json: async () => null } as unknown as Response);
    await api.del("/x/2");
    expect(recibidos).toHaveLength(1);
  });

  it("una cabecera de avisos mal formada se ignora", () => {
    expect(leerAvisos(null)).toEqual([]);
    expect(leerAvisos("%E0%A4%A")).toEqual([]);
    expect(leerAvisos(encodeURIComponent("{\"a\":1}"))).toEqual([]);
    expect(leerAvisos(encodeURIComponent(JSON.stringify(["uno", 2, "dos"])))).toEqual(["uno", "dos"]);
  });
});
