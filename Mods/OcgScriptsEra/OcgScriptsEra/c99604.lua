--99604 すっ裸取り (Strip Bare)
local s,id=GetID()
function s.initial_effect(c)
	--① When opponent activates a monster effect in hand -> negate activation; if Female, can be activated from hand AND SS that monster to your field in Defense Position
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_NEGATE+CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_CHAINING)
	e1:SetCondition(s.condition)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	--Can activate from hand when chaining to an opponent's female monster effect in hand
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetCode(EFFECT_TRAP_ACT_IN_HAND)
	e2:SetCondition(s.handcon)
	c:RegisterEffect(e2)
end

function s.condition(e,tp,eg,ep,ev,re,r,rp)
	if rp==tp or not re:IsActiveType(TYPE_MONSTER) or re:GetActivateLocation()~=LOCATION_HAND then return false end
	if not Duel.IsChainNegatable(ev) then return false end
	if e:GetHandler():IsLocation(LOCATION_HAND) then
		return Era.IsFemale(re:GetHandler())
	end
	return true
end
function s.handcon(e)
	local ct=Duel.GetCurrentChain()
	if ct<=0 then return false end
	local te,p=Duel.GetChainInfo(ct,CHAININFO_TRIGGERING_EFFECT,CHAININFO_TRIGGERING_PLAYER)
	if p==e:GetHandlerPlayer() or not te or not te:IsActiveType(TYPE_MONSTER) then return false end
	return te:GetActivateLocation()==LOCATION_HAND and Era.IsFemale(te:GetHandler())
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	local rc=re:GetHandler()
	if rc and Era.IsFemale(rc) and rc:IsLocation(LOCATION_HAND) then
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,rc,1,0,0)
	end
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local rc=re:GetHandler()
	if Duel.NegateActivation(ev) and rc and Era.IsFemale(rc) and rc:IsRelateToEffect(re)
		and rc:IsLocation(LOCATION_HAND) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and rc:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_DEFENSE) then
		if Duel.SpecialSummon(rc,0,tp,tp,false,false,POS_FACEUP_DEFENSE)>0 then
			Era.SetStatus(rc,ERA_FLAG_NAKED)
			Era.Trigger(e:GetHandler(),"strip_bare",rc,0,e:GetHandler())
		end
	end
end
