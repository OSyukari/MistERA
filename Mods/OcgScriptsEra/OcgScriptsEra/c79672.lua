--79672 強引な姦通 (Forcible Penetration)
local s,id=GetID()
function s.initial_effect(c)
	--① Negate and destroy, then deal the activating duelist's ATK.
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

-- A live reading is ATK + 1, or -1 for an ineligible duelist. A zero reading
-- means there is no campaign source (e.g. search), so use the duel snapshot.
function s.damage(tp)
	local code=Era.DuelistCode(tp)
	if code<=0 then return nil end
	local value=Era.Get("duelist_attack",tp,code)
	if value<0 then return nil end
	if value>0 then return value-1 end
	return EraDuelistAttack and EraDuelistAttack[tp]
end
function s.condition(e,tp,eg,ep,ev,re,r,rp)
	if rp==tp or not Duel.IsChainNegatable(ev) then return false end
	local loc=re:GetActivateLocation()
	if (loc&(LOCATION_HAND+LOCATION_ONFIELD))==0 then return false end
	local rc=re:GetHandler()
	return rc and Era.IsFemale(rc) and s.damage(tp)~=nil
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	if re:GetHandler():IsDestructable() and re:GetHandler():IsRelateToEffect(re) then
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0)
	end
	Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,1-tp,s.damage(tp) or 0)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local rc=re:GetHandler()
	if not Duel.NegateActivation(ev) or not rc:IsRelateToEffect(re) then return end
	if Duel.Destroy(eg,REASON_EFFECT)==0 then return end
	local dam=s.damage(tp)
	if dam==nil then return end
	if dam>0 then Duel.Damage(1-tp,dam,REASON_EFFECT) end
	Era.Trigger(e:GetHandler(),"penetrate",rc,dam,e:GetHandler())
end
