pipeline {
    agent any

    options {
        disableConcurrentBuilds()
    }

    triggers {
        githubPush()
    }

    environment {
        // Container image stored on GitHub Container Registry (GHCR)
        REGISTRY_IMAGE   = "${env.MEDITRACK_IMAGE ?: 'ghcr.io/wajihuddin2580/meditrack-api'}"
        IMAGE_TAG        = "${env.GIT_COMMIT ? env.GIT_COMMIT.take(7) : 'local'}"
        DEPLOY_REPO_URL  = "${env.DEPLOY_REPO_URL ?: 'https://github.com/Wajihuddin2580/meditrack-deploy.git'}"
        DEPLOY_BRANCH    = 'main'
        DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    }

    stages {
        stage('Checkout') {
            steps {
                checkout scm
            }
        }

        stage('Build') {
            steps {
                sh 'dotnet restore MediTrack.slnx'
                sh 'dotnet build MediTrack.slnx -c Release --no-restore'
            }
        }

        stage('Test') {
            steps {
                sh 'dotnet test MediTrack.slnx -c Release --no-build --logger "trx;LogFileName=test-results.trx"'
            }
        }

        stage('Security Checks') {
            steps {
                sh '''
                    set -e
                    dotnet list MediTrack.slnx package --vulnerable --include-transitive | tee vuln.txt
                    if grep -q "has the following vulnerable packages" vuln.txt; then
                        echo "ERROR: Vulnerable NuGet packages detected!"
                        exit 1
                    fi
                '''
                sh 'gitleaks detect --source . --no-banner --redact'
            }
        }

        stage('Docker Build & Trivy Scan') {
            steps {
                sh "docker build -t ${REGISTRY_IMAGE}:${IMAGE_TAG} -t ${REGISTRY_IMAGE}:latest ."
                sh "trivy image --cache-dir /tmp/trivy-cache-${env.BUILD_NUMBER} --scanners vuln --exit-code 1 --severity HIGH,CRITICAL ${REGISTRY_IMAGE}:${IMAGE_TAG}"
            }
        }

        stage('Push Image') {
            when {
                branch 'main'
            }
            steps {
                withCredentials([usernamePassword(credentialsId: 'docker-registry-creds', usernameVariable: 'REG_USER', passwordVariable: 'REG_PASS')]) {
                    sh '''
                        echo "$REG_PASS" | docker login ghcr.io -u "$REG_USER" --password-stdin
                        docker push "${REGISTRY_IMAGE}:${IMAGE_TAG}"
                        docker push "${REGISTRY_IMAGE}:latest"
                    '''
                }
            }
        }

        stage('GitOps Update (meditrack-deploy)') {
            when {
                branch 'main'
            }
            steps {
                withCredentials([string(credentialsId: 'github-deploy-token', variable: 'GIT_TOKEN')]) {
                    sh '''
                        set -e
                        rm -rf deploy-repo
                        AUTH_URL=$(echo "${DEPLOY_REPO_URL}" | sed "s#https://#https://x-access-token:${GIT_TOKEN}@#")
                        git clone --branch "${DEPLOY_BRANCH}" "${AUTH_URL}" deploy-repo
                        cd deploy-repo

                        # Update image tag for Docker Compose (.env.tag) and Kubernetes (k8s/deployment.yaml)
                        echo "IMAGE_TAG=${IMAGE_TAG}" > .image-tag
                        sed -i -E "s|(image:[[:space:]]*${REGISTRY_IMAGE}:)[A-Za-z0-9._-]+|\\1${IMAGE_TAG}|g" k8s/deployment.yaml
                        sed -i -E "s|(image:[[:space:]]*${REGISTRY_IMAGE}:)[A-Za-z0-9._-]+|\\1${IMAGE_TAG}|g" docker-compose.yml

                        git config user.name "jenkins-ci"
                        git config user.email "jenkins-ci@meditrack.local"
                        git add .image-tag k8s/deployment.yaml docker-compose.yml
                        if git diff --cached --quiet; then
                            echo "No image tag changes to commit."
                        else
                            git commit -m "ci: deploy meditrack-api:${IMAGE_TAG}"
                            git push origin "${DEPLOY_BRANCH}"
                        fi
                    '''
                }
            }
        }
    }

    post {
        always {
            cleanWs(deleteDirs: true, notFailBuild: true)
        }
        success {
            echo "MediTrack pipeline succeeded for tag ${IMAGE_TAG}. ArgoCD will auto-sync from meditrack-deploy."
        }
        failure {
            echo "MediTrack pipeline failed. Check console output and fix the failing gate before merging."
        }
    }
}
