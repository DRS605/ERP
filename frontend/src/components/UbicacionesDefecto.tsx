import { nuevaClave } from "../lib/articulos";
import { nombreUbicacion } from "../lib/movimientosStock";
import type { Opcion } from "../lib/tipos";
import type { EstadoUbicaciones, FilaUbicacion } from "../lib/ubicacionesDefecto";
import { SelectorMaestro } from "./Ficha";

interface Props {
  estado: EstadoUbicaciones;
  proveedores: Opcion[];
  /** Nombre de una familia, para decir de quién se hereda. */
  nombreFamilia: (id: string) => string;
}

/** Dónde se guarda un artículo (o los de una familia) en cada almacén: lo que pone él y lo que hereda. */
export function UbicacionesDefecto({ estado, proveedores, nombreFamilia }: Props) {
  const { filas, setFilas, heredadas, almacenes, ubicaciones, puede } = estado;
  if (!estado.ve) return null;
  const cambiar = (clave: string, cambio: Partial<FilaUbicacion>) => setFilas(filas.map((f) => (f.clave === clave ? { ...f, ...cambio } : f)));
  const proveedor = (id: string | null) => (id ? proveedores.find((p) => p.id === id)?.nombre ?? "Un proveedor" : "Cualquiera");
  function anadir() {
    // El primer almacén que aún no la tiene.
    const almacen = almacenes.find((a) => !filas.some((f) => f.almacenId === a.id && !f.proveedorId)) ?? almacenes[0];
    setFilas([...filas, { clave: nuevaClave(), almacenId: almacen.id, ubicacionId: "", proveedorId: "" }]);
  }

  const hay = filas.length > 0 || heredadas.length > 0;
  return (
    <>
      <h3 className="seccion-ficha">Dónde se guarda</h3>
      {estado.fallo ? (
        <p className="ayuda-error" role="alert">No se han podido leer sus ubicaciones: vuelve a abrir la ficha para cambiarlas.</p>
      ) : estado.cargando ? (
        <p className="vacio-ficha">Cargando…</p>
      ) : almacenes.length === 0 && !hay ? (
        <p className="vacio-ficha">Ningún almacén tiene ubicaciones: se crean en Almacén → Almacenes.</p>
      ) : (
        <>
          {!hay && <p className="vacio-ficha">Lo que entra sin decir dónde se queda sin ubicación.</p>}
          {hay && (
            <table className="tabla-ficha tabla-ubicaciones" aria-label="Ubicaciones por defecto">
              <thead>
                <tr><th>Almacén</th><th>Ubicación</th><th>Si lo sirve</th><th aria-label="Quitar" /></tr>
              </thead>
              <tbody>
                {filas.map((f, i) => {
                  const suyas = ubicaciones.filter((u) => u.almacenId === f.almacenId);
                  const elegida = suyas.find((u) => u.id === f.ubicacionId);
                  if (!puede) {
                    return (
                      <tr key={f.clave}>
                        <td data-titulo="Almacén">{almacenes.find((a) => a.id === f.almacenId)?.nombre}</td>
                        <td data-titulo="Ubicación">{elegida && nombreUbicacion(elegida)}</td>
                        <td data-titulo="Si lo sirve">{proveedor(f.proveedorId || null)}</td>
                        <td />
                      </tr>
                    );
                  }
                  return (
                    <tr key={f.clave}>
                      <td data-titulo="Almacén">
                        <select aria-label={`Almacén de la ubicación ${i + 1}`} value={f.almacenId} onChange={(e) => cambiar(f.clave, { almacenId: e.target.value, ubicacionId: "" })}>
                          {almacenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
                        </select>
                      </td>
                      <td data-titulo="Ubicación">
                        <select aria-label={`Ubicación ${i + 1}`} value={f.ubicacionId} onChange={(e) => cambiar(f.clave, { ubicacionId: e.target.value })}>
                          <option value="">Elegir</option>
                          {suyas.map((u) => <option key={u.id} value={u.id}>{nombreUbicacion(u)}</option>)}
                        </select>
                      </td>
                      <td data-titulo="Si lo sirve">
                        <SelectorMaestro id={`ud_proveedor_${i}`} etiqueta={`Proveedor de la ubicación ${i + 1}`} valor={f.proveedorId} opciones={proveedores} vacioTexto="Cualquiera"
                          onCambio={(v) => cambiar(f.clave, { proveedorId: v })} />
                      </td>
                      <td className="acciones-fila">
                        <button type="button" className="btn small ghost" aria-label={`Quitar la ubicación ${i + 1}`} onClick={() => setFilas(filas.filter((x) => x.clave !== f.clave))}>✕</button>
                      </td>
                    </tr>
                  );
                })}
                {heredadas.map((h) => (
                  <tr key={h.id} className="fila-apagada">
                    <td data-titulo="Almacén">{h.almacenNombre}</td>
                    <td data-titulo="Ubicación">
                      {nombreUbicacion({ codigo: h.ubicacionCodigo, nombre: h.ubicacionNombre ?? null })}
                      <span className="dato-menor">De la familia {h.familiaId ? nombreFamilia(h.familiaId) : ""}</span>
                    </td>
                    <td data-titulo="Si lo sirve">{proveedor(h.proveedorId)}</td>
                    <td />
                  </tr>
                ))}
              </tbody>
            </table>
          )}
          {puede && almacenes.length > 0 && <button type="button" className="btn small secondary boton-seccion" onClick={anadir}>+ Añadir ubicación</button>}
        </>
      )}
    </>
  );
}
