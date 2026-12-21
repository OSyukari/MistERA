-- MIA Alien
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
	e:SetOperation(function(e,tp) mia.banishGrave(e,tp,false) end)
	c:RegisterEffect(e)
	for _,code in ipairs({EFFECT_DISABLE,EFFECT_DISABLE_EFFECT,EFFECT_SET_ATTACK_FINAL,EFFECT_SET_DEFENSE_FINAL}) do
		local weaken=Effect.CreateEffect(c)
		weaken:SetType(EFFECT_TYPE_FIELD)
		weaken:SetCode(code)
		weaken:SetRange(LOCATION_MZONE)
		weaken:SetTargetRange(0,LOCATION_MZONE)
		weaken:SetCondition(mia.awake)
		weaken:SetTarget(function(e,tc) return tc==e:GetHandler():GetBattleTarget() end)
		weaken:SetValue(0)
		c:RegisterEffect(weaken)
	end
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	local ct=Duel.GetMatchingGroupCount(Card.IsAbleToRemove,tp,0,LOCATION_GRAVE,nil)
	if chk==0 then return ct>0 end
	Duel.SetOperationInfo(0,CATEGORY_REMOVE,nil,math.min(3,ct),1-tp,LOCATION_GRAVE)
end
