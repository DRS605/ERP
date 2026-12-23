import { useCallback, useEffect, useMemo, useState } from "react";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { nombreTipoAlmacen, type AlmacenCompleto } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { FichaAlmacen } from "./FichaAlmacen";

const lugar = (a: AlmacenCompleto) => [a.direccion?.poblacion, a.direccion?.provincia && a.direccion.provincia !== a.direccion.poblacion ? `(${a.direccion.provincia})` : ""].filter(Boolean).join(" ");

/** Los almacenes de la empresa y los que comparten las demás del grupo. La ficha se abre a página completa (/almacenes/{id}). */
export function Almacenes() {
  const toast = useToast();
  const [almacenes, setAlmacenes] = useState<AlmacenCompleto[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [verBajas, setVerBajas] = useState(false);
  const puede = sesion.tienePermiso("inventario.gestionar");

  const cargar = useCallback(() => {
    api.get<AlmacenCompleto[]>("/inventario/almacenes").then((l) => { setAlmacenes(l ?? []); setError(""); }).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(almacenes, {
    cargar: (id) => api.get<AlmacenCompleto>(`/inventario/almacenes/${id}`),
    alFallar: (m) => toast(m, "err"),
  });

  const filtrados = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    return (almacenes ?? []).filter((a) => (verBajas || a.activo)
      && (!q || [a.codigo, a.nombre, a.responsable, a.depositario, a.matricula, lugar(a)].some((v) => (v ?? "").toLowerCase().includes(q))));
  }, [almacenes, busqueda, verBajas]);
  const bajas = (almacenes ?? []).filter((a) => !a.activo).length;
  const compartidos = (almacenes ?? []).some((a) => a.esCompartido);

  const columnas: Columna<AlmacenCompleto>[] = [
    { clave: "codigo", titulo: "Código", render: (a) => <span className="mono">{a.codigo}</span> },
    {
      clave: "nombre", titulo: "Almacén", valor: (a) => a.nombre,
      render: (a) => (
        <>
          <strong>{a.nombre}</strong>
          {a.esPrincipal && <span className="pill ok marca-baja">Principal</span>}
          {a.bloqueado && <span className="pill err marca-baja" title={a.motivoBloqueo ?? undefined}>Bloqueado</span>}
          {!a.activo && <span className="pill marca-baja">De baja</span>}
        </>
      ),
    },
    { clave: "tipo", titulo: "Tipo", filtro: "opciones", valor: (a) => nombreTipoAlmacen(a.tipo), render: (a) => <>{nombreTipoAlmacen(a.tipo)}{a.depositario && <span className="dato-menor">{a.depositario}</span>}{a.matricula && <span className="dato-menor mono">{a.matricula}</span>}</> },
    { clave: "lugar", titulo: "Población", valor: lugar, render: lugar },
    { clave: "responsable", titulo: "Responsable", valor: (a) => a.responsable ?? "", render: (a) => a.responsable && <>{a.responsable}{a.telefono && <span className="dato-menor">{a.telefono}</span>}</> },
    ...(compartidos ? [{
      clave: "ambito", titulo: "De quién es", filtro: "opciones" as const,
      render: (a: AlmacenCompleto) => (!a.esCompartido ? "De la empresa" : a.esPropio ? "Compartido con el grupo" : "De otra empresa del grupo"),
    }] : []),
    { clave: "ventas", titulo: "Sirve ventas", filtro: "opciones", render: (a) => (a.sirveVentas && a.tipo !== "Transito" ? "Sí" : "No") },
    { clave: "ubicaciones", titulo: "Ubicaciones", numerica: true, valor: (a) => a.ubicaciones, render: (a) => a.ubicaciones || "" },
    { clave: "articulos", titulo: "Artículos con stock", numerica: true, valor: (a) => a.articulos, render: (a) => a.articulos || "" },
  ];
  const tabla = useTabla(columnas, filtrados);

  return (
    <>
      <RutaFicha base="/almacenes" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaAlmacen key={ficha.apertura} almacen={ficha.registro} primero={almacenes?.length === 0} pestana={ficha.consulta.get("pestana") ?? undefined}
            onCerrar={cerrar} onCambio={cargar}
            onGuardado={(guardado, mensaje) => {
              toast(mensaje, "ok");
              cargar();
              // Recién creado, sigue abierto: lo siguiente es ponerle ubicaciones.
              if (guardado) abrir(guardado, new URLSearchParams("pestana=ubicaciones"));
              else cerrar();
            }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Almacenes</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label="Buscar almacenes" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              {(bajas > 0 || verBajas) && (
                <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>
                  {verBajas ? "Mostrando los de baja" : "Incluir los de baja"} <span className="cuenta">{bajas}</span>
                </button>
              )}
              {puede && <button type="button" className="btn small" onClick={() => abrir(null)}>+ Nuevo almacén</button>}
            </div>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {almacenes === null && !error && <p className="muted">Cargando…</p>}
          {almacenes && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["almacén", "almacenes"]} exportarComo="almacenes" claveFila={(a) => a.id} onFila={(a) => abrir(a)}
                vacio={busqueda ? "Ninguno coincide con la búsqueda." : "Aún no hay almacenes. Da de alta el primero."} />
            </div>
          )}
        </div>
      )}
    </>
  );
}
