-- MIA Suicide Bomb
local s,id=GetID()
local mia=Era.MIA
function s.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_ACTIVATE)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetCategory(CATEGORY_DESTROY+CATEGORY_REMOVE)
	e:SetCountLimit(1,id)
	e:SetTarget(s.target)
	e:SetOperation(s.activate)
	c:RegisterEffect(e)
	local repair=Effect.CreateEffect(c)
	repair:SetType(EFFECT_TYPE_QUICK_O)
	repair:SetCode(EVENT_FREE_CHAIN)
	repair:SetCategory(CATEGORY_TODECK)
	repair:SetRange(LOCATION_GRAVE)
	repair:SetCountLimit(1,id+100000)
	repair:SetCost(aux.bfgcost)
	repair:SetTarget(s.repairTarget)
	repair:SetOperation(s.repair)
	c:RegisterEffect(repair)
end
function s.machine(c)
	return c:IsFaceup() and mia.darkMachine(c) and c:IsDestructable()
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.machine,tp,LOCATION_MZONE,0,1,nil)
		and Duel.IsExistingMatchingCard(Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,2,nil) end
	Duel.SetOperationInfo(0,CATEGORY_DESTROY,nil,1,tp,LOCATION_MZONE)
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,2,1-tp,LOCATION_ONFIELD)
end
function s.activate(e,tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_DESTROY)
	local g=Duel.SelectMatchingCard(tp,s.machine,tp,LOCATION_MZONE,0,1,1,nil)
	if #g==0 or Duel.Destroy(g,REASON_EFFECT)==0 then return end
	if not Duel.IsExistingMatchingCard(Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,2,nil) then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local rg=Duel.SelectMatchingCard(tp,Card.IsAbleToRemove,tp,0,LOCATION_ONFIELD,2,2,nil)
	if #rg==2 then Duel.Remove(rg,POS_FACEUP,REASON_EFFECT) end
end
function s.recyclable(c)
	return c:IsFaceup() and c:IsSetCard(SET_MIA) and c:IsAbleToDeck()
end
function s.repairTarget(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(mia.powerCell,tp,0,LOCATION_REMOVED,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TODECK,nil,1,tp,LOCATION_REMOVED)
end
function s.repair(e,tp)
	local count=Duel.GetMatchingGroupCount(mia.powerCell,tp,0,LOCATION_REMOVED,nil)
	if count==0 then return end
	mia.drain(e:GetHandler(),tp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,s.recyclable,tp,LOCATION_REMOVED,0,1,count,nil)
	if #g>0 then Duel.SendtoDeck(g,nil,SEQ_DECKBOTTOM,REASON_EFFECT) end
end
