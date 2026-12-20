import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { diasCortos, proximoTexto, type Zona } from "../lib/zonas";
import { FichaZona } from "./FichaZona";

/**
 * Zonas y rutas de reparto del grupo: días en que sale cada ruta, su transportista, el próximo reparto y
 * cuántos clientes y direcciones de envío van en ella. La ficha se abre a página completa (/zonas-reparto/{id}).
 */
export function ZonasReparto() {
  const toast = useToast();
  const [zonas, setZonas] = useState<Zona[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [verInactivas, setVerInactivas] = useState(false);

  const cargar = useCallback(() => {
    api.get<Zona[]>("/zonas-reparto").then((l) => setZonas(l ?? [])).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(zonas, {
    cargar: (id) => api.get<Zona>(`/zonas-reparto/${id}`),
    alFallar: (m) => toast(m, "err"),
  });

  const visibles = useMemo(() => (zonas ?? []).filter((z) => verInactivas || z.activa), [zonas, verInactivas]);
  const filtradas = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    if (!q) return visibles;
    return visibles.filter((z) => [z.codigo, z.nombre, z.transportista, z.observaciones].some((v) => (v ?? "").toLowerCase().includes(q)));
  }, [visibles, busqueda]);
  const inactivas = (zonas ?? []).filter((z) => !z.activa).length;

  const columnas: Columna<Zona>[] = [
    { clave: "orden", titulo: "Orden", numerica: true, render: (z) => z.orden },
    { clave: "codigo", titulo: "Código", render: (z) => (z.codigo ? <span className="mono">{z.codigo}</span> : "—") },
    {
      clave: "nombre",
      titulo: "Zona / ruta",
      valor: (z) => z.nombre,
      render: (z) => (
        <>
          <strong>{z.nombre}</strong>
          {!z.activa && <span className="pill err marca-baja">Desactivada</span>}
        </>
      ),
    },
    {
      clave: "dias",
      titulo: "Días de reparto",
      valor: (z) => diasCortos(z.diasReparto),
      render: (z) => (z.diasReparto.length ? <span title={z.diasTexto}>{diasCortos(z.diasReparto)}</span> : "Sin días fijos"),
    },
    { clave: "proximo", titulo: "Próximo reparto", valor: (z) => z.proximoReparto ?? "", render: (z) => (z.activa && z.proximoReparto ? proximoTexto(z.proximoReparto) : "—") },
    { clave: "transportista", titulo: "Transportista", filtro: "opciones", valor: (z) => z.transportista ?? "", render: (z) => z.transportista ?? "—" },
    { clave: "clientes", titulo: "Clientes", numerica: true, valor: (z) => z.clientes, render: (z) => z.clientes },
    { clave: "direcciones", titulo: "Direcciones de envío", numerica: true, valor: (z) => z.direcciones, render: (z) => z.direcciones },
  ];
  const tabla = useTabla(columnas, filtradas);

  return (
    <>
      <RutaFicha base="/zonas-reparto" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaZona
            key={ficha.apertura}
            zona={ficha.registro}
            pestana={ficha.consulta.get("pestana") ?? undefined}
            onCerrar={cerrar}
            onGuardado={(_, mensaje) => {
              cerrar();
              toast(mensaje, "ok");
              cargar();
            }}
            onCambio={cargar}
          />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Zonas y rutas de reparto</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label="Buscar zonas" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              {(inactivas > 0 || verInactivas) && (
                <button type="button" className={verInactivas ? "btn small ghost" : "btn small secondary"} aria-pressed={verInactivas}
                  onClick={() => setVerInactivas((v) => !v)}>
                  {verInactivas ? "Mostrando desactivadas" : "Incluir desactivadas"} <span className="cuenta">{inactivas}</span>
                </button>
              )}
              <button className="btn small" onClick={() => abrir(null)}>+ Nueva zona</button>
            </div>
          </div>

          {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
          {zonas === null && !error && <p className="muted">Cargando…</p>}

          {zonas && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["zona", "zonas"]}
                exportarComo="zonas-reparto"
                claveFila={(z) => z.id}
                onFila={(z) => abrir(z)}
                vacio={busqueda ? "Ninguna coincide con la búsqueda." : "Aún no hay zonas de reparto. Da de alta la primera ruta."}
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}
