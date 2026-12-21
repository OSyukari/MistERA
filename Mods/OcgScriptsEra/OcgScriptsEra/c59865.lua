-- MasteⱤꓤ GⱤꓤendios
local s,id=GetID()
local R=Era.Rogue
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddXyzProcedure(c,aux.FALSE,10,2,s.alter,aux.Stringid(id,0),2,s.once)
	local limit=R.effect(c,EFFECT_TYPE_SINGLE,EFFECT_SPSUMMON_CONDITION)
	limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	limit:SetValue(aux.FALSE)
	c:RegisterEffect(limit)
	local purge=R.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS,EVENT_SPSUMMON_SUCCESS)
	purge:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	purge:SetCondition(function() return c:IsSummonType(SUMMON_TYPE_XYZ) end)
	purge:SetOperation(function(e,tp)
		local g=Duel.GetMatchingGroup(function(tc)
			return not Era.IsEraCard(tc) and not R.bound(tc) and tc:IsAbleToRemove()
		end,tp,LOCATION_ONFIELD,0,c)
		if #g>0 then Duel.Remove(g,POS_FACEUP,REASON_EFFECT) end
	end)
	c:RegisterEffect(purge)
	R.avatar(c,function(tc) return tc:IsFaceup() and R.rogue(tc) end)
	local e=R.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_MZONE,1,id+100000)
	e:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(Card.IsDiscardable,tp,LOCATION_HAND,0,1,nil) end
		Duel.DiscardHand(tp,Card.IsDiscardable,1,1,REASON_COST+REASON_DISCARD)
	end)
	e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return R.canBind(e,tp,false) end
		Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA+LOCATION_GRAVE)
	end)
	e:SetOperation(function(e,tp) R.bind(e,tp,false) end)
	c:RegisterEffect(e)
	-- The first pre-draw is the earliest core event after deck initialization.
	local init=R.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS,EVENT_PREDRAW,LOCATION_EXTRA)
	init:SetProperty(EFFECT_FLAG_UNCOPYABLE+EFFECT_FLAG_CANNOT_DISABLE)
	init:SetOperation(s.reveal)
	c:RegisterEffect(init)
end
function s.alter(tc,e,tp)
	return tc:IsFaceup() and tc:IsControler(tp) and R.rogue(tc)
		and not Duel.IsExistingMatchingCard(R.master,tp,LOCATION_MZONE,0,1,nil)
end
function s.once(e,tp,chk)
	if chk==0 then return Duel.GetFlagEffect(tp,id+100000)==0 end
	Duel.RegisterFlagEffect(tp,id+100000,RESET_PHASE+PHASE_END,0,1)
end
function s.reveal(e,tp)
	local c=e:GetHandler()
	e:Reset()
	if Duel.GetTurnCount()~=1 or Duel.GetFlagEffect(tp,id)>0 then return end
	Duel.ConfirmCards(1-tp,c)
	Duel.RegisterFlagEffect(tp,id,0,0,1)
	local wake=R.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS,EVENT_PHASE+PHASE_END)
	wake:SetCountLimit(1)
	wake:SetOperation(function()
		local g=Duel.GetMatchingGroup(R.locked,tp,LOCATION_SZONE,0,nil)
		if #g>0 then Duel.ChangePosition(g,POS_FACEUP_ATTACK) end
	end)
	Duel.RegisterEffect(wake,tp)
end
