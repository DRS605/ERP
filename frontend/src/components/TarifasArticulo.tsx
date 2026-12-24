import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { eurPrecio } from "../lib/format";
import { margen } from "../lib/articulos";
import { porUnidad, precioConIva, textoPrecio, type AmbitoPrecio, type ArticuloEnTarifa } from "../lib/tarifas";
import { DialogoPrecios } from "./DialogoPrecios";

const DE_DONDE: Record<AmbitoPrecio, string> = { Articulo: "Del artículo", Familia: "De la familia", Todos: "General" };

/** El precio de un artículo en cada tarifa: el suyo o el que le toca por su familia, con su margen. Se guarda al aceptar cada uno. */
export function TarifasArticulo({ productoId, nombre, coste, unidad, soloLectura }: { productoId: string; nombre: string; coste: number; unidad: string; soloLectura: boolean }) {
  const [filas, setFilas] = useState<ArticuloEnTarifa[] | null>(null);
  const [error, setError] = useState("");
  const [abierta, setAbierta] = useState<ArticuloEnTarifa | null>(null);
  const cargar = useCallback(() => {
    api.get<ArticuloEnTarifa[]>(`/productos/${productoId}/tarifas`).then((l) => { setFilas(Array.isArray(l) ? l : []); setError(""); }).catch((e: Error) => setError(e.message));
  }, [productoId]);
  useEffect(cargar, [cargar]);

  if (error) return <p className="ayuda-error" role="alert">{error}</p>;
  if (filas === null) return <p className="vacio-ficha">Cargando…</p>;
  if (filas.length === 0) return <p className="vacio-ficha">Sin tarifas: se aplica el precio de ficha.</p>;

  return (
    <>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Precio en cada tarifa">
          <thead>
            <tr><th>Tarifa</th><th>Precio</th><th className="num">Neto sin IVA por {unidad}</th><th className="num">Con IVA</th><th className="num">Margen</th><th>Origen</th><th aria-label="Acciones" /></tr>
          </thead>
          <tbody>
            {filas.map((f) => {
              const hoy = f.linea?.precios.filter((p) => p.vigente) ?? [];
              const m = f.aplicado && !f.aplicado.faltaCambio && coste > 0 ? margen(f.aplicado.neto, coste) : null;
              return (
                <tr key={f.tarifaId} className={f.vigente ? undefined : "fila-apagada"}>
                  <td data-titulo="Tarifa">
                    {f.tarifa}
                    {f.esDefecto && <span className="pill ok">Por defecto</span>}
                    {!f.vigente && <span className="pill">No vigente</span>}
                  </td>
                  <td data-titulo="Precio">
                    {f.linea && hoy.length > 0 && <>{textoPrecio(hoy[0], f.divisa)}{f.linea.unidad && hoy[0].precio !== null && ` por ${porUnidad(f.linea.unidad, f.linea.precioPor)}`}</>}
                    {hoy.length > 1 && <span className="dato-menor">{hoy.length} precios por cantidad</span>}
                    {f.linea && hoy.length === 0 && "Sin existencias hoy"}
                  </td>
                  <td data-titulo="Neto sin IVA" className="num">{f.aplicado?.faltaCambio ? `Sin cambio de ${f.aplicado.faltaCambio}` : f.aplicado ? eurPrecio(f.aplicado.neto) : ""}</td>
                  <td data-titulo="Con IVA" className="num">{f.aplicado && !f.aplicado.faltaCambio ? precioConIva(f.aplicado.netoConIva) : ""}</td>
                  <td data-titulo="Margen" className="num">{m !== null && <span className={m < 0 ? "neg" : undefined}>{m.toLocaleString("es-ES")} %</span>}</td>
                  <td data-titulo="Origen">{f.aplicado?.ambito ? DE_DONDE[f.aplicado.ambito] : f.aplicado?.faltaCambio ? "" : "Ficha del artículo"}</td>
                  <td className="acciones-fila">
                    {(f.linea || !soloLectura) && (
                      <button type="button" className="btn small secondary" aria-label={`${soloLectura ? "Ver" : f.linea ? "Editar" : "Poner"} el precio en ${f.tarifa}`} onClick={() => setAbierta(f)}>
                        {soloLectura ? "Ver" : f.linea ? "Editar" : "Asignar precio"}
                      </button>
                    )}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </div>
      {abierta && (
        <DialogoPrecios titulo={`${nombre} en ${abierta.tarifa}`} tarifa={abierta} linea={abierta.linea} productoId={productoId} soloLectura={soloLectura} onCerrar={() => setAbierta(null)}
          onGuardar={async (datos) => {
            await api.put(`/tarifas/${abierta.tarifaId}/precios`, datos);
            setAbierta(null);
            cargar();
          }}
          onQuitar={abierta.linea ? () => {
            api.del(`/tarifas/precios/${abierta.linea!.id}`).then(cargar).catch((e: Error) => setError(e.message));
            setAbierta(null);
          } : undefined} />
      )}
    </>
  );
}
