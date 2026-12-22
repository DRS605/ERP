import { useEffect, useMemo, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { cantidad, eur } from "../lib/format";
import { descargarListado } from "../lib/listadoTerceros";
import { ESTADOS_NIVEL, estadoNivel, redonda, type EstadoNivel, type SituacionNivel } from "../lib/reposicion";
import { textoDe } from "../lib/tabla";
import { unidadPara } from "../lib/unidades";
import { hoyIso } from "../lib/hoy";
import { DataTable, useTabla, type Columna } from "../components/DataTable";

const EMPRESA = "Toda la empresa";
const nivel = (n: number) => (n > 0 ? cantidad(n) : "—");
const numero = (clave: keyof SituacionNivel, titulo: string, mas?: Partial<Columna<SituacionNivel>>): Columna<SituacionNivel> => ({
  clave, titulo, numerica: true, valor: (n) => n[clave] as number | null, render: (n) => cantidad((n[clave] as number | null) ?? 0), ...mas,
});

const COLUMNAS: Columna<SituacionNivel>[] = [
  numero("referencia", "Código", { numerica: false, soloExportar: true, render: (n) => n.referencia }),
  { clave: "nombre", titulo: "Artículo", exporta: (n) => n.nombre, render: (n) => <div><strong>{n.nombre}</strong> <span className="dato-menor mono">{n.referencia}</span></div> },
  { clave: "familia", titulo: "Familia", filtro: "opciones", valor: (n) => n.familia, render: (n) => n.familia ?? "—" },
  { clave: "almacen", titulo: "Almacén", filtro: "opciones", valor: (n) => n.almacenNombre ?? EMPRESA, render: (n) => n.almacenNombre ?? EMPRESA },
  numero("fisico", "Hay", { render: (n) => <div>{cantidad(n.fisico)} <span className="dato-menor">{unidadPara(n.fisico, n.unidad)}</span></div> }),
  numero("comprometido", "Comprometido", { soloExportar: true }),
  numero("enCamino", "En camino", { soloExportar: true }),
  numero("previsto", "Previsto"),
  numero("minimo", "Mínimo", { render: (n) => nivel(n.minimo) }),
  numero("puntoPedido", "Pedir con", { render: (n) => (n.puntoPedido > 0 ? redonda(n.puntoPedido) : "—") }),
  numero("maximo", "Máximo", { render: (n) => nivel(n.maximo) }),
  numero("consumoDiario", "Consumo al día", { soloExportar: true }),
  numero("coberturaDias", "Días", { render: (n) => (n.coberturaDias === null ? "—" : redonda(n.coberturaDias)) }),
  { clave: "estado", titulo: "Situación", filtro: "opciones", valor: (n) => estadoNivel(n.estado).nombre, render: (n) => <span className={`pill ${estadoNivel(n.estado).tono}`}>{estadoNivel(n.estado).nombre}</span> },
  numero("falta", "Falta", { render: (n) => nivel(n.falta) }),
  numero("exceso", "Sobra", { render: (n) => nivel(n.exceso) }),
  numero("valorExceso", "Valor", { render: (n) => (n.valorExceso > 0 ? eur(n.valorExceso) : "—"), suma: (t) => (t > 0 ? eur(t) : "—") }),
  { clave: "origen", titulo: "Se trae de", soloExportar: true, valor: (n) => n.seTraeDe, render: (n) => n.seTraeDe },
];

/** Informe de los artículos con niveles de stock, por almacén y en toda la empresa, y cómo está cada uno hoy. */
export function NivelesDeStock() {
  const navegar = useNavigate();
  const toast = useToast();
  const [datos, setDatos] = useState<SituacionNivel[] | null>(null);
  const [estado, setEstado] = useState<EstadoNivel | null>(null);
  const [error, setError] = useState("");
  const [imprimiendo, setImprimiendo] = useState(false);

  useEffect(() => {
    api.get<SituacionNivel[]>("/compras/reposicion/niveles").then(setDatos).catch((e: Error) => setError(e.message));
  }, []);

  const filas = useMemo(() => (datos ?? []).filter((n) => !estado || n.estado === estado), [datos, estado]);
  const tabla = useTabla(COLUMNAS, filas);

  /** Imprime lo que se ve: con sus filtros y en su orden. */
  async function imprimir() {
    setImprimiendo(true);
    await descargarListado("/informes/pdf", `niveles-de-stock-${hoyIso()}.pdf`, {
      titulo: "Niveles de stock", subtitulo: estado ? estadoNivel(estado).nombre : null,
      columnas: tabla.columnas.map((c) => ({ titulo: c.titulo, numerica: !!c.numerica })),
      filas: tabla.visibles.map((n) => tabla.columnas.map((c) => textoDe(c.render(n)).replace(/\s+/g, " ").trim())),
      totales: tabla.columnas.map((c) => (c.clave === "nombre" ? "Total" : c.suma ? textoDe(c.suma(tabla.sumas[c.clave] ?? 0)) : "")),
    }).catch((e: Error) => toast(e.message, "err"));
    setImprimiendo(false);
  }

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Niveles de stock</h1>
        <div className="acciones-lista">
          {sesion.tienePermiso("compra.leer") && <Link className="btn secondary" to="/reposicion">Reponer lo que falta</Link>}
          {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn" onClick={imprimir} disabled={imprimiendo || tabla.visibles.length === 0}>Imprimir PDF</button>}
        </div>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!datos && !error && <p className="vacio-ficha">Cargando…</p>}
      {datos && datos.length === 0 && <p className="vacio-ficha">Ningún artículo tiene niveles de stock. Se ponen en su ficha, en la pestaña Almacén.</p>}
      {datos && datos.length > 0 && (
        <>
          <div className="filtro-criterio">
            <div className="segmentado situaciones-precio" role="group" aria-label="Situación">
              <button type="button" className={estado === null ? "activo" : ""} aria-pressed={estado === null} onClick={() => setEstado(null)}>Todos <span className="cuenta">{datos.length}</span></button>
              {ESTADOS_NIVEL.map((e) => (
                <button key={e.valor} type="button" className={estado === e.valor ? "activo" : ""} aria-pressed={estado === e.valor} onClick={() => setEstado(e.valor)}>
                  {e.nombre} <span className="cuenta">{datos.filter((n) => n.estado === e.valor).length}</span>
                </button>
              ))}
            </div>
          </div>
          <div className="tarjeta-lista">
            <DataTable tabla={tabla} nombres={["nivel", "niveles"]} exportarComo="niveles-de-stock" claveFila={(n) => `${n.productoId}|${n.almacenId ?? ""}`} vacio="Ningún artículo está en esa situación."
              onFila={(n) => navegar(`/productos/${n.productoId}?pestana=almacen`)} />
          </div>
        </>
      )}
    </div>
  );
}
