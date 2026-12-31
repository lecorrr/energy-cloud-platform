{{/* One application. Its values of this cluster are in a file with the same name, unless it says which. */}}
{{- define "root.application" -}}
apiVersion: argoproj.io/v1alpha1
kind: Application
metadata:
  name: {{ .name }}
  namespace: argocd
  annotations:
    argocd.argoproj.io/sync-wave: {{ .application.wave | quote }}
spec:
  project: {{ .application.project | default "platform" }}
  source:
    repoURL: {{ required "repository" .Values.repository }}
    targetRevision: {{ .Values.revision | quote }}
    path: {{ .application.path }}
    helm:
      releaseName: {{ .name }}
      valueFiles:
        {{- range .application.values | default (list .name) }}
        - /deploy/clusters/{{ required "cluster" $.Values.cluster }}/{{ . }}.yaml
        {{- end }}
      {{- with .known }}
      valuesObject: {{ toYaml . | nindent 8 }}
      {{- end }}
  destination:
    server: https://kubernetes.default.svc
    namespace: {{ .application.namespace }}
  syncPolicy:
    automated: { prune: true, selfHeal: true }
    retry:
      limit: 10
      backoff: { duration: 5s, factor: 2, maxDuration: 1m }
    syncOptions:
      - CreateNamespace=true
      # Some definitions of the operators are larger than what fits into an annotation.
      - ServerSideApply=true
      - ApplyOutOfSyncOnly=true
{{- end }}
