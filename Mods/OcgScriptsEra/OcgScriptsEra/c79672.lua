--79672 強引な姦通 (Forcible Penetration)
local s,id=GetID()
function s.initial_effect(c)
	--① Quick-Play: When opponent activates a female card's effect in hand or on field -> negate activation, destroy it, and inflict 1500 damage to opponent
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_NEGATE+CATEGORY_DESTROY+CATEGORY_DAMAGE)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_CHAINING)
	e1:SetCondition(s.condition)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.condition(e,tp,eg,ep,ev,re,r,rp)
	if rp==tp or not Duel.IsChainNegatable(ev) then return false end
	local loc=re:GetActivateLocation()
	if (loc&(LOCATION_HAND+LOCATION_ONFIELD))==0 then return false end
	local rc=re:GetHandler()
	return rc and Era.IsFemale(rc)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	if re:GetHandler():IsDestructable() and re:GetHandler():IsRelateToEffect(re) then
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0)
	end
	Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,1-tp,1500)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local rc=re:GetHandler()
	if Duel.NegateActivation(ev) and rc:IsRelateToEffect(re) then
		Duel.Destroy(eg,REASON_EFFECT)
	end
	local dam=Era.Get("penis_damage",tp,0)
	if dam<=0 then dam=1500 end
	Duel.Damage(1-tp,dam,REASON_EFFECT)
	Era.Trigger(e:GetHandler(),"penetrate",rc,dam,e:GetHandler())
end
