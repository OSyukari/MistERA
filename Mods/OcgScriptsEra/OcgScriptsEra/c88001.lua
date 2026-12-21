local s,id=GetID()
local X=Era.Eyes
function s.search(tc) return tc:IsSetCard(SET_MILLENNIUM_OCG) and tc:IsAbleToHand() end
function s.mill(tc) return tc:IsLevel(1) and tc:IsAbleToGrave() end
function s.initial_effect(c)
	X.trigger(c,EVENT_SUMMON_SUCCESS,0,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK,0,1,nil)
			or Duel.IsExistingMatchingCard(s.mill,tp,LOCATION_DECK,0,1,nil) end
		local search=Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK,0,1,nil)
		if search and Duel.IsExistingMatchingCard(s.mill,tp,LOCATION_DECK,0,1,nil) then
			search=Duel.SelectOption(tp,aux.Stringid(id,2),aux.Stringid(id,3))==0
		end
		e:SetLabel(search and 1 or 0)
	end,function(e,tp)
		if e:GetLabel()==1 then X.search(tp,s.search,LOCATION_DECK)
		else
			local tc=X.pick(tp,s.mill,LOCATION_DECK,0,HINTMSG_TOGRAVE)
			if tc then Duel.SendtoGrave(tc,REASON_EFFECT) end
		end
	end)
	X.effect(c,EFFECT_TYPE_IGNITION,LOCATION_GRAVE,nil,1,s.fuse,nil,nil,s.cost):SetCategory(CATEGORY_SPECIAL_SUMMON+CATEGORY_FUSION_SUMMON)
	X.battle(c,true)
	X.boundEnd(c)
end
function s.material(tc,e)
	return tc:IsType(TYPE_MONSTER) and not tc:IsImmuneToEffect(e) and (not tc:IsLocation(LOCATION_GRAVE) or tc:IsAbleToRemove())
end
function s.fusion(tc,e,tp,g)
	return tc:IsType(TYPE_FUSION) and tc:IsRace(RACE_UNCONFIRMED)
		and tc:IsCanBeSpecialSummoned(e,SUMMON_TYPE_FUSION,tp,false,false) and tc:CheckFusionMaterial(g,nil,tp)
end
function s.available(cost,e,tp,materials)
	local g=materials:Clone()
	g:Sub(cost)
	return Duel.IsExistingMatchingCard(s.fusion,tp,LOCATION_EXTRA,0,1,nil,e,tp,g)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	local g=Duel.GetMatchingGroup(Card.IsAbleToRemoveAsCost,tp,LOCATION_GRAVE,0,c)
	local mat=Duel.GetMatchingGroup(s.material,tp,LOCATION_HAND+LOCATION_MZONE+LOCATION_GRAVE,0,c,e)
	if chk==0 then return c:IsAbleToRemoveAsCost() and g:CheckSubGroup(s.available,2,2,e,tp,mat) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local cost=g:SelectSubGroup(tp,s.available,false,2,2,e,tp,mat)
	cost:AddCard(c)
	Duel.Remove(cost,POS_FACEUP,REASON_COST)
end
function s.fuse(e,tp)
	local g=Duel.GetMatchingGroup(s.material,tp,LOCATION_HAND+LOCATION_MZONE+LOCATION_GRAVE,0,nil,e)
	local fc=X.pick(tp,s.fusion,LOCATION_EXTRA,0,HINTMSG_SPSUMMON,e,tp,g)
	if not fc then return end
	local mat=Duel.SelectFusionMaterial(tp,fc,g,nil,tp)
	if not mat or #mat==0 then return end
	fc:SetMaterial(mat)
	local grave=mat:Filter(Card.IsLocation,nil,LOCATION_GRAVE)
	mat:Sub(grave)
	local why=REASON_EFFECT+REASON_MATERIAL+REASON_FUSION
	if #grave>0 then Duel.Remove(grave,POS_FACEUP,why) end
	if #mat>0 then Duel.SendtoGrave(mat,why) end
	Duel.BreakEffect()
	if Duel.SpecialSummon(fc,SUMMON_TYPE_FUSION,tp,tp,false,false,POS_FACEUP)>0 then fc:CompleteProcedure() end
end
