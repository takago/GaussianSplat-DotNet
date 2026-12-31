# Sourced by publish.sh after checking source refs and prepared artifact hashes.
# No checkout or push here. Only the final atomic push in publish.sh publishes.
prepare_upm_commit(){
  local refs pushed parent
  if git show-ref --verify --quiet "refs/tags/$upm_tag"; then
    fail 'Local UPM tag exists; inspect manually'
  fi
  refs=$(git ls-remote origin refs/heads/upm "refs/tags/$upm_tag")
  pushed=$(git ls-remote "$push_url" refs/heads/upm "refs/tags/$upm_tag")
  [[ "$refs" == "$pushed" ]] || fail 'Fetch/push UPM refs differ'
  [[ -z $(awk -v ref="refs/tags/$upm_tag" '$2==ref{print $1}' <<< "$refs") ]] || fail 'Remote UPM tag exists; no overwrite'
  parent=$(awk '$2=="refs/heads/upm"{print $1}' <<< "$refs")
  local -a parent_args=()
  if [[ -n $parent ]]; then
    [[ $parent =~ ^[0-9a-f]{40}$ ]] || fail 'Invalid remote UPM parent'
    git fetch --no-tags origin refs/heads/upm
    [[ $(git rev-parse FETCH_HEAD) == "$parent" ]] || fail 'Remote UPM changed; retry after review'
    parent_args=(--parent "$parent")
  fi
  upm_commit=$(python3 tools/upm-git-tree.py "$upm" "$tag" "$head" "${parent_args[@]}")
  [[ $upm_commit =~ ^[0-9a-f]{40}$ ]] || fail 'Invalid UPM commit'
  [[ $(git rev-parse "$upm_commit^{commit}") == "$upm_commit" ]] || fail 'Missing UPM commit'
  if [[ -n $parent ]]; then
    [[ $(git rev-parse "$upm_commit^1") == "$parent" ]] || fail 'Wrong UPM parent'
  fi
  echo "UPM commit: $upm_commit"
}
