-- 99452 Shelter of the Abyssal Womb (シェルター・オブ・アビサル・ウーム / 胎獄への逃避)
local s,id=GetID()

function s.initial_effect(c)
	-- ①a On opponent attack (targeted Female monster OR direct attack with Female duelist)
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_REMOVE+CATEGORY_DESTROY+CATEGORY_DAMAGE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_ATTACK_ANNOUNCE)
	e1:SetCondition(s.atkcon)
	e1:SetOperation(s.atkop)
	c:RegisterEffect(e1)
	-- ①b On opponent field monster effect activation: negate & destroy + Kantai 2 a face-up Female monster
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_NEGATE+CATEGORY_DESTROY+CATEGORY_REMOVE)
	e2:SetType(EFFECT_TYPE_ACTIVATE)
	e2:SetCode(EVENT_CHAINING)
	e2:SetCondition(s.negcon)
	e2:SetTarget(s.negtg)
	e2:SetOperation(s.negop)
	c:RegisterEffect(e2)
end

function s.rmfilter(c)
	return c:IsFaceup() and Era.IsFemale(c) and c:IsAbleToRemove()
end

function s.atkcon(e,tp,eg,ep,ev,re,r,rp)
	local a=Duel.GetAttacker()
	if not a or not a:IsControler(1-tp) then return false end
	local at=Duel.GetAttackTarget()
	if at==nil then
		return Era.WombPrison.PlayerCanStart(tp)
	end
	return at:IsControler(tp) and at:IsFaceup() and Era.IsFemale(at) and at:IsAbleToRemove()
end
function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	local a=Duel.GetAttacker()
	local at=Duel.GetAttackTarget()
	local ok=false
	if at==nil then
		ok=Era.WombPrison.StartPlayer(e,tp,2,id)
		if ok then
			Duel.Damage(tp,2000,REASON_EFFECT)
			if Duel.GetLP(tp)<=0 then
				Era.WombPrison.Notify(id,"player_defeated",tp,e:GetHandler(),nil,2000)
			else
				Era.WombPrison.Notify(id,"player_damaged",tp,e:GetHandler(),nil,2000)
			end
		end
	elseif at:IsControler(tp) and at:IsFaceup() and Era.IsFemale(at) then
		ok=Era.WombPrison.StartMonster(e,tp,at,2,id)
	end
	if Duel.NegateAttack() and a and a:IsRelateToBattle() then
		Duel.Destroy(a,REASON_EFFECT)
	elseif a and a:IsLocation(LOCATION_MZONE) then
		Duel.Destroy(a,REASON_EFFECT)
	end
	if ok then
		Era.WombPrison.ApplyEscapeExLock(e,tp)
	end
end

function s.negcon(e,tp,eg,ep,ev,re,r,rp)
	return rp==1-tp and re:IsActiveType(TYPE_MONSTER) and re:GetActivateLocation()==LOCATION_MZONE
		and Duel.IsChainNegatable(ev)
		and Duel.IsExistingMatchingCard(s.rmfilter,tp,LOCATION_MZONE,0,1,nil)
end
function s.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	if re:GetHandler():IsDestructable() and re:GetHandler():IsRelateToEffect(re) then
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0)
	end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,1,tp,LOCATION_MZONE)
end
function s.negop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local tc=Duel.SelectMatchingCard(tp,s.rmfilter,tp,LOCATION_MZONE,0,1,1,nil):GetFirst()
	if not tc then return end
	if Duel.NegateActivation(ev) and re:GetHandler():IsRelateToEffect(re) then
		Duel.Destroy(eg,REASON_EFFECT)
	end
	if Era.WombPrison.StartMonster(e,tp,tc,2,id) then
		Era.WombPrison.ApplyEscapeExLock(e,tp)
	end
end
