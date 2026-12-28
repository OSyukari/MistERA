--59800 トリップアロマリリス－マグノリア (Trip Aromalilith Magnolia)
local s,id=GetID()
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddFusionProcMix(c,true,true,
		aux.FilterBoolFunction(Card.IsSetCard,SET_TRIP_AROMA),
		function(tc) return tc:IsRace(RACE_PLANT) or tc:IsOriginalRace(RACE_PLANT) end)
	--① Ignition (HOPT): send 1 opp Spell/Trap to GY, then +1 player Aphrodisiac Counter on opponent
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOGRAVE)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.tgtg)
	e1:SetOperation(s.tgop)
	c:RegisterEffect(e1)
	--② Quick (HOPT): when opp activates S/T, Tribute 1 opp monster with Aphrodisiac Counter, negate & destroy, then +1 player Aphrodisiac Counter on opponent
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_NEGATE+CATEGORY_DESTROY+CATEGORY_RELEASE)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_CHAINING)
	e2:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id+100000)
	e2:SetCondition(s.negcon)
	e2:SetTarget(s.negtg)
	e2:SetOperation(s.negop)
	c:RegisterEffect(e2)
	--Attack & post-attack binding narration (JP 攻撃時強制誘発 + 攻撃後強制誘発)
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e3:SetCode(EVENT_ATTACK_ANNOUNCE)
	e3:SetOperation(s.atkop)
	c:RegisterEffect(e3)
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_BATTLED)
	e4:SetCondition(function(e) return Duel.GetAttacker()==e:GetHandler() end)
	e4:SetOperation(function(e,tp) Era.Trigger(e:GetHandler(),"attack_direct",nil,1,e:GetHandler(),tp) end)
	c:RegisterEffect(e4)
end

local function getPlayerAphro(p)
	return Duel.GetFlagEffect(p,COUNTER_APHRODISIAC)>0 and Duel.GetFlagEffectLabel(p,COUNTER_APHRODISIAC) or 0
end
local function addPlayerAphro(p,delta)
	local cur=getPlayerAphro(p)+(delta or 1)
	if cur<0 then cur=0 end
	if Duel.GetFlagEffect(p,COUNTER_APHRODISIAC)==0 then
		Duel.RegisterFlagEffect(p,COUNTER_APHRODISIAC,0,0,1,cur)
	else
		Duel.SetFlagEffectLabel(p,COUNTER_APHRODISIAC,cur)
	end
	return cur
end

function s.stfilter(c)
	return c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToGrave()
end
function s.tgtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.stfilter,tp,0,LOCATION_ONFIELD,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOGRAVE,nil,1,1-tp,LOCATION_ONFIELD)
end
function s.tgop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,s.stfilter,tp,0,LOCATION_ONFIELD,1,1,nil)
	if #g>0 and Duel.SendtoGrave(g,REASON_EFFECT)>0 then
		local ct=addPlayerAphro(1-tp,1)
		Era.Trigger(c,"arouse",nil,ct,c,tp)
	end
end

function s.relfilter(c)
	return c:IsFaceup() and c:GetCounter(COUNTER_APHRODISIAC)>0 and c:IsReleasableByEffect()
end
function s.negcon(e,tp,eg,ep,ev,re,r,rp)
	return ep==1-tp and re:IsActiveType(TYPE_SPELL+TYPE_TRAP) and Duel.IsChainNegatable(ev)
		and Duel.IsExistingMatchingCard(s.relfilter,tp,0,LOCATION_MZONE,1,nil)
end
function s.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	if re:GetHandler():IsDestructable() and re:GetHandler():IsRelateToEffect(re) then
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0)
	end
end
function s.negop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_RELEASE)
	local g=Duel.SelectMatchingCard(tp,s.relfilter,tp,0,LOCATION_MZONE,1,1,nil)
	if #g>0 and Duel.Release(g,REASON_EFFECT)>0 then
		if Duel.NegateActivation(ev) then
			if re:GetHandler():IsRelateToEffect(re) then
				Duel.Destroy(eg,REASON_EFFECT)
			end
			local ct=addPlayerAphro(1-tp,1)
			Era.Trigger(c,"negate",nil,ct,c,tp)
		end
	end
end

function s.atkop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local bc=Duel.GetAttackTarget()
	if bc then
		Era.Trigger(c,"attack_monster",bc,1,c,tp)
	else
		Era.Trigger(c,"attack_direct",nil,1,c,tp)
	end
end
