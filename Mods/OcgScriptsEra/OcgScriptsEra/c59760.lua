-- MIA Predator
local s,id=GetID()
local mia=Era.MIA
function s.initial_effect(c)
	mia.xyz(c,id,4)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_IGNITION)
	e:SetCategory(CATEGORY_REMOVE)
	e:SetRange(LOCATION_MZONE)
	e:SetCountLimit(1,id)
	e:SetCost(mia.detach)
	e:SetTarget(s.target)
	e:SetOperation(s.banish)
	c:RegisterEffect(e)
	for _,code in ipairs({EFFECT_PIERCE,EFFECT_EXTRA_ATTACK}) do
		local boost=Effect.CreateEffect(c)
		boost:SetType(EFFECT_TYPE_SINGLE)
		boost:SetCode(code)
		boost:SetCondition(mia.awake)
		boost:SetValue(1)
		c:RegisterEffect(boost)
	end
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetFieldGroupCount(tp,0,LOCATION_DECK)>=3
		and Duel.IsPlayerCanRemove(1-tp) end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,3,1-tp,LOCATION_DECK)
end
function s.banish(e,tp)
	local g=Duel.GetDecktopGroup(1-tp,3)
	if #g==0 then return end
	mia.suppressMove(e,tp,EVENT_REMOVE)
	Duel.Remove(g,POS_FACEUP,REASON_EFFECT)
end
