#!/usr/bin/env python3
"""Guard source-container cache, deadlines, provenance and Docker stage boundaries."""
from pathlib import Path
from fnmatch import fnmatchcase
import re
import unittest
import xml.etree.ElementTree as ET
import yaml

ROOT = Path(__file__).resolve().parents[2]
SDK_WORKFLOWS = ('dotnet.yml', 'release.yml', 'stratum-portability.yml')


def require_coordinated_sdk(versions, image_version):
    if set(versions) != set(SDK_WORKFLOWS) or any(version != image_version for version in versions.values()):
        paths = ', '.join('.github/workflows/' + name for name in SDK_WORKFLOWS)
        raise ValueError(f'SDK image {image_version} and CI_DOTNET_SDK must advance together. '
                         f'Update CI_DOTNET_SDK in all three files: {paths}. '
                         f'Dependabot updates the Dockerfile, not these workflow variables. Found: {versions}')


def serviced_image(docker, family, minimum, stage=None):
    if not re.fullmatch(r'10\.0\.[0-9]+', minimum):
        raise ValueError('Expected a stable .NET 10 policy minimum')
    suffix = ' AS ' + re.escape(stage) if stage else ''
    matches = re.findall(r'^FROM (mcr\.microsoft\.com/dotnet/' + family +
                         r':(10\.0\.[0-9]+)-resolute@sha256:[0-9a-f]{64})' + suffix + r'$',
                         docker, re.M)
    if len(matches) != 1 or int(matches[0][1].split('.')[-1]) < int(minimum.split('.')[-1]):
        raise ValueError('Expected one digest-pinned .NET 10 image at or above the reviewed minimum')
    return matches[0]


class WorkflowPolicyTests(unittest.TestCase):
    def test_previous_sdk_is_confined_to_read_only_archive_acceptance(self):
        jobs = yaml.safe_load((ROOT / '.github/workflows/release.yml').read_text())['jobs']
        consumers = [name for name, job in jobs.items()
                     if any('--previous-sdk' in step.get('run', '') for step in job['steps'])]
        self.assertEqual(['archive-runtime-check'], consumers)
        job = jobs[consumers[0]]
        self.assertEqual({'contents': 'read'}, job['permissions'])
        self.assertIn('build-release', job['needs'])
        self.assertIn(consumers[0], jobs['publish-release']['needs'])
        self.assertFalse(any('upload-artifact' in step.get('uses', '') for step in job['steps']))

    def test_tag_version_checked_before_resolver_outputs(self):
        jobs = yaml.safe_load((ROOT / '.github/workflows/release.yml').read_text())['jobs']
        resolver, = [s['run'] for s in jobs['resolve-release']['steps'] if s.get('id') == 'release']
        self.assertIn('if [[ "$GITHUB_REF" == refs/tags/* ]]; then\n'
                      '  version="$GITHUB_REF_NAME"\n'
                      '  python3 scripts/release/current-upgrade-guide.py --tag "$version"\nelse', resolver)
        self.assertLess(resolver.index('--tag "$version"'), resolver.index('>> "$GITHUB_OUTPUT"'))

    def test_release_notes_receive_resolved_source(self):
        jobs = yaml.safe_load((ROOT / '.github/workflows/release.yml').read_text())['jobs']
        job = jobs['publish-release']
        self.assertIn('resolve-release', job['needs'])
        step, = [item for item in job['steps'] if item.get('name') == 'Write release-note preamble']
        self.assertEqual('${{ needs.resolve-release.outputs.source_commit }}', step['env']['RELEASE_SOURCE'])
        self.assertEqual('python3 scripts/release/render-release-doc.py notes "$RELEASE_SOURCE" "$GITHUB_REPOSITORY" release-notes.md',
                         step['run'].strip())

    def test_ghcr_qualification_is_opt_in_and_has_only_registry_write_permission(self):
        workflow = yaml.load((ROOT / '.github/workflows/release.yml').read_text(), Loader=yaml.BaseLoader)
        self.assertEqual('false', workflow['on']['workflow_dispatch']['inputs']['qualify_ghcr']['default'])
        job = workflow['jobs']['qualify-ghcr']
        self.assertEqual("github.event_name == 'workflow_dispatch' && inputs.qualify_ghcr && !startsWith(github.ref, 'refs/tags/')", job['if'])
        self.assertEqual({'contents': 'read', 'packages': 'write'}, job['permissions'])
        run = next(s for s in job['steps'] if 'qualify-registry-publication.py' in s.get('run', ''))
        self.assertIn('/miningcore-release-qualification', run['run'])
        self.assertNotIn(':latest', run['run'])
        self.assertNotIn('continue-on-error', run)

    def test_publication_requires_explicit_registry_qualification(self):
        for filename, job, step_name, variable in (
            ('release.yml', 'publish-release', 'Require completed GHCR qualification', 'GHCR_PUBLICATION_QUALIFIED'),
            ('docker-image.yml', 'build', 'Validate Docker Hub publication destination', 'DOCKERHUB_PUBLICATION_QUALIFIED')):
            workflow = yaml.load((ROOT / '.github/workflows' / filename).read_text(), Loader=yaml.BaseLoader)
            steps = workflow['jobs'][job]['steps']
            gate = next(s for s in steps if s['name'] == step_name)
            self.assertEqual('${{ vars.' + variable + ' }}', gate['env']['PUBLICATION_QUALIFIED'])
            self.assertIn('"$PUBLICATION_QUALIFIED" != true', gate['run'])
            self.assertIn('exit 1', gate['run'])
            self.assertNotIn('continue-on-error', gate)
            if filename == 'release.yml':
                self.assertNotIn('if', gate)
            for step in steps:
                if 'docker/login-action@' in step.get('uses', '') or 'publish-verified-image.py' in step.get('run', ''):
                    self.assertLess(steps.index(gate), steps.index(step))

    def test_production_contents_gates_cannot_skip_or_follow_publication(self):
        workflow = yaml.load((ROOT / '.github/workflows/release.yml').read_text(), Loader=yaml.BaseLoader)
        for job_name, build_name, check_name in [
            ('source-container-check', 'Build source container', 'Reject lab artifacts in source container layers'),
            ('container-check', 'Build packaged container', 'Reject lab artifacts in packaged container layers')]:
            steps = workflow['jobs'][job_name]['steps']
            check = next(s for s in steps if s['name'] == check_name)
            build = next(s for s in steps if s['name'] == build_name)
            self.assertGreater(steps.index(check), steps.index(build))
            self.assertNotIn('if', check)
            self.assertNotIn('continue-on-error', check)
            self.assertIn('verify-production-contents.py --image', check['run'])
        steps = workflow['jobs']['build-release']['steps']
        inspection = next(s for s in steps if s['name'] == 'Inspect release archive')
        upload = next(s for s in steps if s['name'] == 'Upload tested release archive')
        self.assertLess(steps.index(inspection), steps.index(upload))
        self.assertIn('verify-production-contents.py --archive', inspection['run'])
        self.assertNotIn('if', inspection)
        self.assertNotIn('continue-on-error', inspection)
        source_steps = workflow['jobs']['source-container-check']['steps']
        self.assertTrue(any('test-production-contents.py' in s.get('run', '') for s in source_steps))
        for script in ('package-linux-x64.sh', 'collect-linux-release-assets.sh'):
            self.assertIn('verify-production-contents.py', (ROOT / 'scripts/release' / script).read_text())
        hub = yaml.load((ROOT / '.github/workflows/docker-image.yml').read_text(), Loader=yaml.BaseLoader)
        steps = hub['jobs']['build']['steps']
        check = next(s for s in steps if 'verify-production-contents.py --image' in s.get('run', ''))
        self.assertNotIn('if', check)
        self.assertNotIn('continue-on-error', check)
        builds = [s for s in steps if 'docker/build-push-action@' in s.get('uses', '')]
        self.assertEqual(2, len(builds))
        self.assertEqual('false', builds[0]['with']['push'])
        self.assertEqual('true', builds[0]['with']['load'])
        self.assertLess(steps.index(builds[0]), steps.index(check))
        self.assertLess(steps.index(check), steps.index(builds[1]))
        self.assertEqual("github.event_name == 'workflow_dispatch'", builds[1]['if'])
        self.assertEqual('true', builds[1]['with']['push'])
        self.assertEqual('mode=max', builds[1]['with']['provenance'])
        self.assertEqual('true', builds[1]['with']['sbom'])

    def test_registry_digest_inspection_precedes_every_release_promotion(self):
        release = yaml.load((ROOT / '.github/workflows/release.yml').read_text(), Loader=yaml.BaseLoader)
        steps = release['jobs']['publish-release']['steps']
        record = next(s for s in steps if s.get('id') == 'recorded-container')
        gate = next(s for s in steps if s['name'] == 'Verify staged registry image contents before release promotion')
        self.assertEqual('${{ steps.image.outputs.name }}', gate['env']['IMAGE_NAME'])
        self.assertEqual('${{ steps.recorded-container.outputs.digest }}', gate['env']['IMAGE_DIGEST'])
        self.assertIn('--registry-image "$IMAGE_NAME@$IMAGE_DIGEST"', gate['run'])
        self.assertGreater(steps.index(gate), steps.index(record))
        self.assertNotIn('if', gate, 'Resumed publications must recheck the recorded digest too')
        self.assertNotIn('continue-on-error', gate)
        for name in ('Publish and verify durable GitHub Release', 'Promote and verify release container tags'):
            promotion = next(s for s in steps if s['name'] == name)
            self.assertGreater(steps.index(promotion), steps.index(gate))
            self.assertNotIn('if', promotion)
            self.assertNotIn('continue-on-error', promotion)

        hub = yaml.load((ROOT / '.github/workflows/docker-image.yml').read_text(), Loader=yaml.BaseLoader)
        steps = hub['jobs']['build']['steps']
        build = next(s for s in steps if s.get('id') == 'push')
        self.assertEqual('127.0.0.1:5000/miningcore:candidate', build['with']['tags'])
        self.assertEqual('linux/amd64', build['with']['platforms'])
        promotion = next(s for s in steps if s['name'] == 'Promote and record verified Docker Hub image digest')
        self.assertLess(steps.index(build), steps.index(promotion))
        self.assertEqual("github.event_name == 'workflow_dispatch'", promotion['if'])
        self.assertNotIn('continue-on-error', promotion)
        self.assertEqual('${{ steps.push.outputs.digest }}', promotion['env']['IMAGE_DIGEST'])
        self.assertFalse(any('--registry-image' in s.get('run', '') for s in steps),
                         'The publisher owns private inspection; do not duplicate the pull')
        self.assertIn('publish-verified-image.py', promotion['run'])
        self.assertIn('--source "127.0.0.1:5000/miningcore@$IMAGE_DIGEST"', promotion['run'])
        self.assertIn('--destination "docker.io/$DOCKERHUB_REPOSITORY:latest"', promotion['run'])
        self.assertEqual('${{ vars.DOCKERHUB_REPOSITORY }}', promotion['env']['DOCKERHUB_REPOSITORY'])
        validation = next(s for s in steps if s['name'] == 'Validate Docker Hub publication destination')
        login = next(s for s in steps if s['name'] == 'Log in to Docker Hub')
        self.assertLess(steps.index(validation), steps.index(login))
        self.assertEqual(promotion['if'], validation['if'])
        self.assertNotIn('continue-on-error', validation)
        self.assertIn('exit 1', validation['run'])
        self.assertNotIn('theretromike', (ROOT / '.github/workflows/docker-image.yml').read_text())

    def test_docker_hub_trigger_covers_publication_inputs(self):
        workflow = yaml.load((ROOT / '.github/workflows/docker-image.yml').read_text(), Loader=yaml.BaseLoader)
        paths = workflow['on']['pull_request']['paths']
        for path in ('Dockerfile', '.dockerignore', '.github/workflows/release.yml',
                     '.github/workflows/docker-image.yml', 'scripts/release/publish-verified-image.py',
                     'scripts/release/verify-production-contents.py', 'scripts/release/test-publish-verified-image.py',
                     'scripts/release/test-production-contents.py', 'scripts/release/test-container-workflow-policy.py',
                     'scripts/test-lab/validate-registry-content-gate.py'):
            with self.subTest(path=path):
                self.assertTrue(any(fnmatchcase(path, pattern) for pattern in paths))

    def test_publication_tool_versions_are_recorded_in_summaries(self):
        for filename, jobs in (('release.yml', ('registry-content-check', 'publish-release')),
                               ('docker-image.yml', ('build',))):
            workflow = yaml.load((ROOT / '.github/workflows' / filename).read_text(), Loader=yaml.BaseLoader)
            for job_name in jobs:
                step = next(s for s in workflow['jobs'][job_name]['steps']
                            if 'install -y --no-install-recommends skopeo' in s.get('run', ''))
                self.assertNotIn('if', step)
                self.assertNotIn('continue-on-error', step)
                self.assertIn('skopeo --version | tee -a "$GITHUB_STEP_SUMMARY"', step['run'])
                self.assertIn("dpkg-query --show --showformat='${Package} ${Version}\\n' skopeo", step['run'])
                if 'install -y --no-install-recommends skopeo python3-yaml' in step['run']:
                    self.assertIn('skopeo python3-yaml | tee -a "$GITHUB_STEP_SUMMARY"', step['run'])

    def test_candidates_are_private_and_live_boundary_test_is_mandatory(self):
        release = yaml.load((ROOT / '.github/workflows/release.yml').read_text(), Loader=yaml.BaseLoader)
        hub = yaml.load((ROOT / '.github/workflows/docker-image.yml').read_text(), Loader=yaml.BaseLoader)
        for job in (release['jobs']['publish-release'], hub['jobs']['build']):
            service = job['services']['candidate-registry']
            self.assertEqual(['127.0.0.1:5000:5000'], service['ports'])
            self.assertRegex(service['image'], r'^registry@sha256:[0-9a-f]{64}$')
            for option in ('--read-only', '--cap-drop=ALL', '--security-opt=no-new-privileges', '--tmpfs='):
                self.assertIn(option, service['options'])
            builder = next(s for s in job['steps'] if 'docker/setup-buildx-action@' in s.get('uses', ''))
            self.assertEqual('network=host', builder['with']['driver-opts'])
            self.assertIn('[registry."127.0.0.1:5000"]', builder['with']['buildkitd-config-inline'])
        steps = release['jobs']['publish-release']['steps']
        build = next(s for s in steps if s.get('id') == 'local-container')
        metadata = next(s for s in steps if s.get('id') == 'metadata')
        self.assertEqual('127.0.0.1:5000/miningcore', metadata['with']['images'])
        copy = next(s for s in steps if s.get('id') == 'container')
        self.assertNotIn('uses', copy, 'Public publication must not build again')
        self.assertIn('publish-verified-image.py', copy['run'])
        self.assertIn('--source "127.0.0.1:5000/miningcore@$IMAGE_DIGEST"', copy['run'])
        self.assertEqual('${{ steps.local-container.outputs.digest }}', copy['env']['IMAGE_DIGEST'])
        self.assertLess(steps.index(build), steps.index(copy))
        self.assertEqual(build['if'], copy['if'])
        self.assertNotIn('continue-on-error', copy)
        self.assertIn('registry-content-check', release['jobs']['publish-release']['needs'])
        test_job = release['jobs']['registry-content-check']
        self.assertNotIn('if', test_job)
        self.assertNotIn('continue-on-error', test_job)
        for job in (test_job, hub['jobs']['build']):
            test = next(s for s in job['steps'] if 'validate-registry-content-gate.py' in s.get('run', ''))
            self.assertNotIn('if', test)
            self.assertNotIn('continue-on-error', test)
        tests = next(s for s in test_job['steps'] if 'test-publish-verified-image.py' in s.get('run', ''))
        self.assertNotIn('if', tests)

    def test_container_servicing_tags_match_reviewed_policy(self):
        policy = ET.parse(ROOT / 'src/Miningcore/RuntimeDependencyPolicy.props')
        minimum = policy.findtext('./PropertyGroup/MiningcoreRuntimeMinimum')
        versions = {name: yaml.load((ROOT / '.github/workflows' / name).read_text(),
                                   Loader=yaml.BaseLoader).get('env', {}).get('CI_DOTNET_SDK')
                    for name in SDK_WORKFLOWS}
        source = (ROOT / 'Dockerfile').read_text()
        packaged = (ROOT / 'packaging/docker/Dockerfile.release').read_text()
        private_minimum = policy.findtext('./PropertyGroup/MiningcorePrivateSdkMinimum')
        require_coordinated_sdk(versions, serviced_image(source, 'sdk', private_minimum, 'build-dependencies')[1])
        runtime = serviced_image(source, 'aspnet', minimum, 'runtime-dependencies')
        self.assertEqual(runtime, serviced_image(packaged, 'aspnet', minimum))
        portability = yaml.safe_load((ROOT / '.github/workflows/stratum-portability.yml').read_text())
        runs = '\n'.join(step.get('run', '') for step in portability['jobs']['alpine-musl']['steps'])
        self.assertRegex(runs, r'mcr\.microsoft\.com/dotnet/sdk:\$\{\{ env\.CI_DOTNET_SDK \}\}-alpine[\d.]+@sha256:[0-9a-f]{64}\s')

    def test_jammy_archive_uses_digest_pinned_native_dependencies(self):
        script = (ROOT / 'scripts/release/test-archive-runtime.sh').read_text()
        jammy = script.partition('22.04)')[2].partition(';;')[0]
        images = re.findall(r'^\s*image=(.*)$', jammy, re.MULTILINE)
        self.assertEqual(1, len(images), 'Expected one image selection for Ubuntu 22.04')
        self.assertRegex(images[0], r'^mcr\.microsoft\.com/dotnet/runtime-deps:8\.0-jammy@sha256:[0-9a-f]{64}$')

    def test_sdk_drift_names_every_workflow_to_update(self):
        current = dict.fromkeys(SDK_WORKFLOWS, '10.0.404')
        require_coordinated_sdk(current, '10.0.404')
        cases = [(current, '10.0.405')]
        for name in SDK_WORKFLOWS:
            cases.extend([(dict(current, **{name: '10.0.405'}), '10.0.404'),
                          (dict(current, **{name: None}), '10.0.404')])
        for versions, image in cases:
            with self.subTest(versions=versions, image=image):
                with self.assertRaises(ValueError) as failure:
                    require_coordinated_sdk(versions, image)
                for name in SDK_WORKFLOWS:
                    self.assertIn('.github/workflows/' + name, str(failure.exception))

    def test_dependabot_matches_both_dockerfiles_with_hostless_names(self):
        # Dependabot stores registry separately from name (upstream issue #16574).
        # This checks our selectors against these manifests, not the hosted updater.
        config = yaml.safe_load((ROOT / '.github/dependabot.yml').read_text())
        docker = next(item for item in config['updates'] if item['package-ecosystem'] == 'docker')
        group = docker['groups']['dotnet-images']
        self.assertEqual('dependency-name', group['group-by'])
        self.assertEqual('weekly', docker['schedule']['interval'])
        self.assertEqual('dev', docker['target-branch'])
        discovered = set()
        for relative in ('Dockerfile', 'packaging/docker/Dockerfile.release'):
            path = Path(relative)
            directory = '/' if path.parent == Path('.') else '/' + path.parent.as_posix()
            self.assertIn(directory, docker['directories'])
            names = re.findall(r'^FROM mcr\.microsoft\.com/(dotnet/[^: ]+):',
                               (ROOT / relative).read_text(), re.M)
            self.assertTrue(names, relative)
            for name in names:
                with self.subTest(file=relative, dependency=name):
                    discovered.add((relative, name))
                    self.assertTrue(any(fnmatchcase(name, item['dependency-name']) for item in docker['allow']),
                                    f'Dependabot allow rules exclude {name}; omit the registry hostname')
                    self.assertTrue(any(fnmatchcase(name, pattern) for pattern in group['patterns']))
                    ignored = {kind for item in docker['ignore'] if fnmatchcase(name, item['dependency-name'])
                               for kind in item.get('update-types', [])}
                    self.assertEqual({'version-update:semver-major', 'version-update:semver-minor'}, ignored)
        self.assertEqual({('Dockerfile', 'dotnet/sdk'), ('Dockerfile', 'dotnet/aspnet'),
                          ('packaging/docker/Dockerfile.release', 'dotnet/aspnet')}, discovered)

    def test_runtime_image_can_advance_without_raising_host_floor(self):
        for version in ('10.0.15', '10.0.16'):
            with self.subTest(version=version):
                image = f'FROM mcr.microsoft.com/dotnet/aspnet:{version}-resolute@sha256:' + 'a' * 64
                self.assertEqual(version, serviced_image(image, 'aspnet', '10.0.15')[1])
        for version in ('10.0.14', '10.0.9', '10.0.16-preview.1', '11.0.0'):
            with self.subTest(version=version), self.assertRaises(ValueError):
                serviced_image(f'FROM mcr.microsoft.com/dotnet/aspnet:{version}-resolute@sha256:' + 'a' * 64,
                               'aspnet', '10.0.15')
        for suffix in ('', '@sha256:short', '@sha256:' + 'z' * 64):
            with self.subTest(suffix=suffix), self.assertRaises(ValueError):
                serviced_image('FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-resolute' + suffix,
                               'aspnet', '10.0.15')

    def test_required_source_lanes_enforce_private_sdk_and_canonical_catchup(self):
        workflow = yaml.load((ROOT / '.github/workflows/dotnet.yml').read_text(), Loader=yaml.BaseLoader)
        job = workflow['jobs']['build-ubuntu-source']
        self.assertEqual('Build Ubuntu ${{ matrix.ubuntu }} source', job['name'])
        self.assertEqual('ubuntu-${{ matrix.ubuntu }}', job['runs-on'])
        self.assertEqual(['24.04', '26.04'], job['strategy']['matrix']['ubuntu'])
        self.assertNotIn('if', job)
        self.assertNotIn('continue-on-error', job)
        self.assertNotIn('env', job)
        steps = job['steps']
        self.require_private_sdk_build(steps)
        sentinel = next(step for step in steps if 'check-canonical-servicing.sh' in step.get('run', ''))
        self.assertNotIn('if', sentinel)
        self.assertNotIn('continue-on-error', sentinel)
        self.assertIs(steps[-1], sentinel)
        fixtures = next(step for step in workflow['jobs']['build']['steps']
                        if 'test-apphost-discovery-fixtures.py' in step.get('run', ''))
        self.assertNotIn('if', fixtures)
        self.assertNotIn('continue-on-error', fixtures)
        self.assertIn('"$publish_dir/scripts/release/check-runtime.sh" "$publish_dir" "$(command -v dotnet)"',
                      (ROOT / 'scripts/release/test-ubuntu-source-build.sh').read_text())

    def require_source_validation(self, steps, *additional):
        required = list(additional)
        for script in ('test-ubuntu-source-build.sh', 'test-ubuntu-native-vectors.sh'):
            matches = [step for step in steps if script in step.get('run', '')]
            self.assertEqual(1, len(matches), f'Expected exactly one invocation of {script}')
            required.extend(matches)
        for step in required:
            self.assertNotIn('if', step, step['name'])
            self.assertNotIn('continue-on-error', step, step['name'])

    def test_private_source_builds_remain_explicit_and_validate_published_runtime(self):
        workflow = yaml.load((ROOT / '.github/workflows/dotnet.yml').read_text(), Loader=yaml.BaseLoader)
        option = workflow['on']['workflow_dispatch']['inputs']['private_source_builds']
        self.assertEqual('boolean', option['type'])
        self.assertEqual('false', option['default'])
        job = workflow['jobs']['build-private-ubuntu-source']
        self.assertEqual("github.event_name == 'workflow_dispatch' && inputs.private_source_builds", job['if'])
        self.assertNotIn('continue-on-error', job)
        self.assertNotIn('env', job, 'Do not pin the private lane to the system runtime')
        self.assertEqual(['24.04', '26.04'], job['strategy']['matrix']['ubuntu'])
        steps = job['steps']
        self.assertFalse(any('check-canonical-servicing.sh' in step.get('run', '') for step in steps))
        self.require_private_sdk_build(steps)

    def require_private_sdk_build(self, steps):
        setup = next(step for step in steps if 'actions/setup-dotnet@' in step.get('uses', ''))
        self.assertEqual('${{ env.CI_DOTNET_SDK }}', setup['with']['dotnet-version'])
        self.assertEqual('${{ runner.temp }}/miningcore-dotnet', setup['env']['DOTNET_INSTALL_DIR'])
        build = next(step for step in steps if './build-ubuntu-' in step.get('run', ''))
        self.assertIn('export MININGCORE_PRIVATE_DOTNET_ROOT="$DOTNET_ROOT"', build['run'])
        self.assertIn('./build-ubuntu-${{ matrix.ubuntu }}.sh', build['run'])
        self.assertIn('echo "DOTNET_ROOT_X64=$DOTNET_ROOT" >> "$GITHUB_ENV"', build['run'])
        self.assertIn('export PATH="$DOTNET_ROOT:/usr/bin:$PATH"', build['run'])
        self.assertIn('printf \'%s\\n\' /usr/bin "$DOTNET_ROOT" >> "$GITHUB_PATH"', build['run'])
        selection = next(step for step in steps
                         if step['name'] == 'Verify persisted private SDK and native toolchain selection')
        self.assertLess(steps.index(build), steps.index(selection))
        for token in ('${PATH#"$DOTNET_ROOT:/usr/bin:"}',
                      'test "$(command -v dotnet)" = "$DOTNET_ROOT/dotnet"',
                      'test "$(command -v cmake)" = /usr/bin/cmake',
                      'test "$(command -v c++)" = /usr/bin/c++'):
            self.assertIn(token, selection['run'])
        self.require_source_validation(steps, setup, build, selection)

    def test_required_source_check_runs_for_every_dev_pull_request(self):
        workflow = yaml.load((ROOT / '.github/workflows/release.yml').read_text(), Loader=yaml.BaseLoader)
        trigger = workflow['on']['pull_request']
        self.assertEqual(['dev'], trigger['branches'])
        for key in ('paths', 'paths-ignore', 'branches-ignore', 'types'):
            self.assertNotIn(key, trigger, 'Required source check must report on every dev PR')
        job = workflow['jobs']['source-container-check']
        self.assertEqual('Test source container', job['name'])
        self.assertNotIn('if', job, 'Required source check must not be skipped by a job condition')
        self.assertNotIn('needs', job, 'Required source check must run independently of other jobs')
        self.assertNotIn(job.get('continue-on-error'), ('true', True))

    def test_required_source_check_name_is_unique(self):
        matches = []
        for path in sorted((ROOT / '.github/workflows').iterdir()):
            if path.suffix not in ('.yml', '.yaml'):
                continue
            workflow = yaml.load(path.read_text(), Loader=yaml.BaseLoader)
            for job_id, job in workflow.get('jobs', {}).items():
                if job.get('name') == 'Test source container':
                    matches.append((path.name, job_id))
        self.assertEqual([('release.yml', 'source-container-check')], matches,
                         'A duplicate check name could satisfy the required gate with another job')

    def test_source_container_policy(self):
        workflow = yaml.load((ROOT / '.github/workflows/release.yml').read_text(), Loader=yaml.BaseLoader)
        job = workflow['jobs']['source-container-check']
        steps = job['steps']
        builds = [step for step in steps if 'docker/build-push-action@' in step.get('uses', '')]
        self.assertEqual(3, len(builds))
        self.assertTrue(all(int(step['timeout-minutes']) > 0 for step in builds))
        listener = next(step for step in steps if step['name'] == 'Test protected container listeners from host loopback')
        self.assertLessEqual(sum(int(step['timeout-minutes']) for step in builds)
                             + int(listener['timeout-minutes']), int(job['timeout-minutes']) - 5)
        for step in steps:
            self.assertNotIn(step.get('continue-on-error'), ('true', True))
            for key, value in step.get('with', {}).items():
                if key.startswith('cache-'): self.assertNotIn('ignore-error', value)
        self.assertEqual('dependency-cache', builds[0]['with']['target'])
        self.assertEqual('type=cacheonly', builds[0]['with']['outputs'])
        for step in builds[1:]:
            self.assertNotIn('cache-to', step['with'])
            self.assertEqual(builds[0]['with']['cache-from'], step['with']['cache-from'])
        budgets = [int(re.search(r'MININGCORE_CONTAINER_APT_TIMEOUT_SECONDS=(\d+)',
                                step['with']['build-args'])[1]) for step in builds]
        self.assertTrue(all(0 < budget <= 420 for budget in budgets))
        self.assertEqual(1, len(set(budgets)))
        # Reserve time for TERM/KILL, base pulls and the observed cold cache export.
        self.assertGreaterEqual(int(builds[0]['timeout-minutes']) * 60, budgets[0] + 10 + 180 + 120)
        tests = next(step for step in steps if step['name'] == 'Test bounded container build failure propagation')
        self.assertIn('python3 -B', tests['run'])
        checkout = next(step for step in steps if step['name'] == 'Checkout source')
        self.assertEqual('${{ env.SOURCE_SHA }}', checkout['with']['ref'])

    def test_source_checkout_and_every_image_reference_use_the_same_identity(self):
        workflow = yaml.load((ROOT / '.github/workflows/release.yml').read_text(), Loader=yaml.BaseLoader)
        job = workflow['jobs']['source-container-check']
        self.assertEqual('${{ github.event.pull_request.head.sha || github.sha }}', job['env']['SOURCE_SHA'])
        references = 0
        for step in job['steps']:
            for text, expected in ((step.get('run', ''), '"miningcore-source-test:$SOURCE_SHA"'),
                                   (step.get('with', {}).get('tags', ''), 'miningcore-source-test:${{ env.SOURCE_SHA }}')):
                count = text.count('miningcore-source-test:')
                self.assertEqual(count, text.count(expected), step['name'])
                references += count
        self.assertGreater(references, 1)

    def test_release_and_warmer_dependency_cache_inputs_match(self):
        release = yaml.load((ROOT / '.github/workflows/release.yml').read_text(), Loader=yaml.BaseLoader)
        warmer = yaml.load((ROOT / '.github/workflows/source-container-cache.yml').read_text(), Loader=yaml.BaseLoader)
        dependency = next(step['with'] for step in release['jobs']['source-container-check']['steps']
                          if step.get('with', {}).get('target') == 'dependency-cache')
        refresh = next(step['with'] for step in warmer['jobs']['dependencies']['steps']
                       if step.get('with', {}).get('target') == 'dependency-cache')
        # Even a lower, otherwise valid timeout changes the APT layer cache key.
        self.assertEqual(dependency['build-args'], refresh['build-args'])
        self.assertEqual(dependency['cache-to'], refresh['cache-to'])

    def test_default_branch_dependency_refresh_is_bounded_and_never_publishes(self):
        workflow = yaml.load((ROOT / '.github/workflows/source-container-cache.yml').read_text(), Loader=yaml.BaseLoader)
        self.assertEqual({'contents': 'read'}, workflow['permissions'])
        self.assertEqual({'push', 'schedule', 'workflow_dispatch'}, set(workflow['on']))
        self.assertEqual(['dev'], workflow['on']['push']['branches'])
        job = workflow['jobs']['dependencies']
        builds = [step for step in job['steps'] if 'docker/build-push-action@' in step.get('uses', '')]
        self.assertEqual(1, len(builds))
        build = builds[0]
        self.assertLess(int(build['timeout-minutes']), int(job['timeout-minutes']))
        options = build['with']
        self.assertEqual('dependency-cache', options['target'])
        self.assertEqual('type=cacheonly', options['outputs'])
        self.assertEqual('false', options['push'])
        self.assertEqual('true', options['no-cache'])
        self.assertEqual('true', options['pull'])
        self.assertNotIn('ignore-error', options['cache-to'])
        self.assertEqual('MININGCORE_CONTAINER_APT_TIMEOUT_SECONDS=420', options['build-args'])

    def test_standalone_source_image_ci_keeps_bounded_acquisition(self):
        workflow = yaml.load((ROOT / '.github/workflows/docker-image.yml').read_text(), Loader=yaml.BaseLoader)
        job = workflow['jobs']['build']
        build = next(step for step in job['steps'] if 'docker/build-push-action@' in step.get('uses', ''))
        budget = int(re.search(r'MININGCORE_CONTAINER_APT_TIMEOUT_SECONDS=(\d+)', build['with']['build-args'])[1])
        self.assertTrue(0 < budget <= 420)
        self.assertLess(int(build['timeout-minutes']), int(job['timeout-minutes']))

    def test_docker_dependency_and_default_image_boundaries(self):
        docker = (ROOT / 'Dockerfile').read_text()
        stages = re.findall(r'^FROM .* AS (\S+)$', docker, re.M)
        self.assertEqual('runtime', stages[-1])
        self.assertEqual(2, docker.count('source=scripts/release/container-apt-install.sh,'))
        self.assertEqual(2, docker.count('ARG MININGCORE_CONTAINER_APT_TIMEOUT_SECONDS=1800'))
        self.assertNotIn('COPY scripts/release/container-apt-install.sh', docker)
        self.assertIn('bash /tmp/container-apt-install.sh --install-recommends', docker)
        dependency = docker.split('FROM scratch AS dependency-cache\n')[1].split('\nFROM ')[0]
        self.assertIn('--from=build-dependencies', dependency)
        self.assertIn('--from=runtime-dependencies', dependency)
        self.assertNotIn('--from=builder ', dependency)
        self.assertIn('**/__pycache__/', (ROOT / '.dockerignore').read_text())


if __name__ == '__main__':
    unittest.main()
