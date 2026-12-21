local s,id,S=c59753,59753,Era.Slime
local loc=LOCATION_MZONE+LOCATION_GRAVE
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddFusionProcMix(c,false,true,function(tc)
		return tc:IsFusionSetCard(SET_SLIME) and S.level(tc)>=7
	end,S.material,S.material,S.material)
	local a=S.effect(c,0,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O,nil,EVENT_SPSUMMON_SUCCESS,nil,s.capture)
	a:SetProperty(EFFECT_FLAG_DELAY)
	a:SetCondition(function() return c:IsSummonType(SUMMON_TYPE_FUSION) end)
	a:SetTarget(s.target)
	local b=S.effect(c,1,EFFECT_TYPE_IGNITION,LOCATION_MZONE,nil,nil,s.capture,"copy")
	b:SetCondition(function(e,tp) return S.count(tp)==0 end)
	b:SetTarget(s.target)
	local function aura(code,min,value)
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_FIELD)
		e:SetRange(LOCATION_MZONE)
		e:SetCode(code)
		e:SetTargetRange(LOCATION_MZONE,0)
		e:SetCondition(function() return S.count(c:GetControler())>=min end)
		e:SetTarget(function(e,tc) return tc:IsSetCard(SET_SLIME) end)
		if value then e:SetValue(value) end
		c:RegisterEffect(e)
	end
	aura(EFFECT_UPDATE_ATTACK,1,function() return 300*S.count(c:GetControler()) end)
	aura(EFFECT_PIERCE,2)
	aura(EFFECT_CANNOT_BE_EFFECT_TARGET,3,aux.tgoval)
	local r=S.effect(c,2,EFFECT_TYPE_IGNITION,LOCATION_MZONE,nil,CATEGORY_SPECIAL_SUMMON,s.revive,"copy")
	r:SetCondition(function(e,tp) return S.count(tp)>=4 end)
	r:SetCost(s.cost)
	r:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(S.recruit,tp,LOCATION_GRAVE,0,1,nil,e,tp) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_GRAVE)
	end)
	local lock=Effect.CreateEffect(c)
	lock:SetType(EFFECT_TYPE_FIELD)
	lock:SetCode(EFFECT_CANNOT_ACTIVATE)
	lock:SetRange(LOCATION_MZONE)
	lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	lock:SetTargetRange(0,1)
	lock:SetCondition(function() return S.count(c:GetControler())>=5 end)
	lock:SetValue(function(e,re) return re:IsActiveType(TYPE_SPELL+TYPE_TRAP) end)
	c:RegisterEffect(lock)
end
function s.victim(c)
	return (not c:IsLocation(LOCATION_MZONE) or c:IsFaceup()) and c:IsType(TYPE_MONSTER) and Era.IsFemale(c)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_SZONE)>0 and Duel.IsExistingMatchingCard(s.victim,tp,0,loc,1,nil) end
end
function s.capture(e,tp)
	local filter=aux.NecroValleyFilter(s.victim)
	for i=1,5 do
		if Duel.GetLocationCount(1-tp,LOCATION_SZONE)<=0 or not Duel.IsExistingMatchingCard(filter,tp,0,loc,1,nil) then break end
		if i>1 and not Duel.SelectYesNo(tp,aux.Stringid(id,0)) then break end
		if not S.place(e,tp,S.choose(tp,filter,0,loc),500,1-tp) then break end
	end
end
function s.payment(tc,tp)
	return Era.IsSeedbed(tc) and tc:IsAbleToGraveAsCost() and Duel.GetMZoneCount(tp,tc)>0
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.payment,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil,tp) end
	local tc=S.choose(tp,s.payment,LOCATION_ONFIELD,LOCATION_ONFIELD,HINTMSG_TOGRAVE,tp)
	e:SetLabelObject(tc)
	Duel.SendtoGrave(tc,REASON_COST)
end
function s.revive(e,tp)
	if Duel.GetLocationCount(tp,LOCATION_MZONE)<=0 then return end
	local tc=S.choose(tp,aux.NecroValleyFilter(S.recruit),LOCATION_GRAVE,0,HINTMSG_SPSUMMON,e,tp)
	if tc and Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)>0 then
		Era.Trigger(e:GetHandler(),"slime_birth",e:GetLabelObject(),500)
	end
end
